using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public static class AiChat
    {
        private const ulong HASH_PLAY_AMBIENT_SPEECH = 0x8E04FEDD28D42462;
        private const ulong HASH_DISPLAY_KEYBOARD = 0x00DC833F2568DBF6;
        private const ulong HASH_UPDATE_KEYBOARD = 0x0CF2B696BBF945AE;
        private const ulong HASH_GET_KEYBOARD_RESULT = 0x8362B09B91893647;
        private const ulong HASH_TASK_TURN_PED_TO_FACE_ENTITY = 0x5AD23D40115353AC;

        private const string DEFAULT_MODEL = "gemini-3.5-flash-lite";
        private const string FALLBACK_MODEL = "gemini-3.1-flash-lite";

        private static readonly string[] KeyPaths =
        {
            @"scripts\BlueLineLSPDFR\gemini_key.txt",
            @"scripts\gemini_key.txt",
            @"mods\scripthook\scripts\BlueLineLSPDFR\gemini_key.txt",
            @"mods\scripthook\scripts\gemini_key.txt"
        };

        private static readonly object _lock = new object();
        private static bool _requestInFlight = false;
        private static bool _keyboardOpen = false;
        private static Ped _activeKeyboardPed = null;
        private static Ped _lastSpokenPed = null;

        private static Ped _pendingReplyPed = null;
        private static string _pendingQuestion = null;
        private static string _pendingReplyText = null;
        private static string _pendingError = null;
        private static bool _pendingIsTest = false;

        private static readonly Dictionary<int, List<string>> _history = new Dictionary<int, List<string>>();
        private static string _cachedKey = null;

        private static string LoadApiKey()
        {
            if (!string.IsNullOrEmpty(_cachedKey)) return _cachedKey;
            foreach (string path in KeyPaths)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    string k = File.ReadAllText(path).Trim();
                    if (k.Length > 10)
                    {
                        _cachedKey = k;
                        return k;
                    }
                }
                catch { }
            }
            return null;
        }

        private static Ped FindTargetPed()
        {
            Ped me = Game.Player.Character;

            // 1) Active traffic stop driver if nearby
            if (TrafficStopAndALPR.State != StopState.None
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead
                && TrafficStopAndALPR.TargetDriver.Position.DistanceTo(me.Position) < 14f)
            {
                return TrafficStopAndALPR.TargetDriver;
            }

            // 2) Keep talking to the same ped if still right next to them
            if (_lastSpokenPed != null && _lastSpokenPed.Exists() && !_lastSpokenPed.IsDead
                && _lastSpokenPed.Position.DistanceTo(me.Position) < 10f)
            {
                return _lastSpokenPed;
            }

            // 3) Active callout suspect or witness if nearby
            Ped best = null;
            float bestDist = 14f;
            foreach (Ped s in Callouts.CallSuspects)
            {
                if (s == null || !s.Exists() || s.IsDead) continue;
                float d = s.Position.DistanceTo(me.Position);
                if (d < bestDist) { bestDist = d; best = s; }
            }
            foreach (Ped w in Callouts.CallWitnesses)
            {
                if (w == null || !w.Exists() || w.IsDead) continue;
                float d = w.Position.DistanceTo(me.Position);
                if (d < bestDist) { bestDist = d; best = w; }
            }
            if (best != null) return best;

            // 4) Nearest civilian
            foreach (Ped p in World.GetNearbyPeds(me.Position, 10f))
            {
                if (p == null || !p.Exists() || p == me || p.IsDead) continue;
                if (PartnerAndBackup.PartnerPed != null && p == PartnerAndBackup.PartnerPed) continue;
                float d = p.Position.DistanceTo(me.Position);
                if (d < bestDist) { bestDist = d; best = p; }
            }
            return best;
        }

        private static bool IsSimpleGreetingOrIdCheck(string line)
        {
            string l = line.ToLowerInvariant();
            if (l.Contains("step out") || l.Contains("get out") || l.Contains("arrest") || l.Contains("warrant")
                || l.Contains("hands up") || l.Contains("search") || l.Contains("illegal") || l.Contains("weapon")
                || l.Contains("gun") || l.Contains("knife") || l.Contains("stole") || l.Contains("drugs"))
                return false;
            return l.Contains("hello") || l.Contains("hi ") || l.Contains("hey") || l.Contains("second to talk")
                || l.Contains("license") || l.Contains("your id") || l.Contains("registration")
                || l.Contains("where are you coming") || l.Contains("where are you headed") || l.Contains("how are you");
        }

        private static bool IsAskingForId(string line)
        {
            string l = line.ToLowerInvariant();
            return l.Contains("license") || l.Contains(" id") || l.EndsWith("id") || l.Contains("id?") || l.Contains("registration");
        }

        private static bool IsAskingToStepOut(string line)
        {
            string l = line.ToLowerInvariant();
            return l.Contains("step out") || l.Contains("get out of the");
        }

        private static string BuildSystemPrompt(Ped target, PedRecord rec, string currentLine)
        {
            bool isWitness = Callouts.CallWitnesses.Contains(target);
            bool inCar = target.IsInVehicle();
            StringBuilder sb = new StringBuilder();
            sb.Append("You are roleplaying as a real person talking to a police officer in Los Santos / Blaine County (GTA V). ");
            sb.Append("Directly answer the officer's LATEST question first — never ignore what they asked. ");
            sb.Append("Reply in 1 or 2 short natural spoken sentences (max 30 words). Plain text only, no quotes, no markdown. ");
            sb.Append("Your character: Name=").Append(rec.FullName)
              .Append(", Gender=").Append(rec.Gender)
              .Append(", DOB=").Append(rec.DOB)
              .Append(", License=").Append(rec.License)
              .Append(", Warrant=").Append(rec.HasWarrant ? ("YES (" + rec.WarrantReason + ")") : "No")
              .Append(", Armed=").Append(rec.IsArmed ? "Yes (concealed)" : "No")
              .Append(", BAC=").Append(rec.BacLevel.ToString("0.00")).Append("%")
              .Append(", OralSwab=").Append(rec.OralSwabResult)
              .Append(", InVehicle=").Append(inCar ? "Yes (stay seated unless asked to step out)" : "No (standing)")
              .Append(", PriorHistory=").Append(rec.PriorHistory).Append(". ");

            if (rec.FoundItems.Count > 0)
            {
                sb.Append("Items you have: ");
                for (int i = 0; i < rec.FoundItems.Count; i++)
                {
                    if (i > 0) sb.Append("; ");
                    sb.Append(rec.FoundItems[i].Name);
                    if (rec.FoundItems[i].IsIllegal) sb.Append(" (ILLEGAL)");
                }
                sb.Append(". ");
            }

            if (isWitness)
                sb.Append("Role: You are a helpful WITNESS/CALLER speaking to the officer. ");
            else if (Callouts.ActiveType != CalloutType.None)
                sb.Append("Current 911 Callout: ").Append(Callouts.CallTitle).Append(" - ").Append(Callouts.CallDetails).Append(". ");
            else if (TrafficStopAndALPR.State != StopState.None && TrafficStopAndALPR.TargetDriver == target)
                sb.Append("Current Traffic Stop Reason: ").Append(TrafficStopAndALPR.StopReason).Append(". ");

            if (IsAskingForId(currentLine))
                sb.Append("The officer just asked for your ID/license. Respond directly about giving it (or refusing if sovereign/hostile). ");
            else if (IsSimpleGreetingOrIdCheck(currentLine))
                sb.Append("This is a normal greeting or routine question. Answer politely or nervously and use [ACTION:NONE]. ");

            sb.Append("If BAC >= 0.08 sound slightly buzzed/slurred. You may lie about illegal items unless caught. ");
            sb.Append("At the very end append EXACTLY two tags: ");
            sb.Append("[MOOD:CALM|NERVOUS|ANGRY|SCARED] and [ACTION:NONE|SURRENDER|FLEE|FIGHT|STEPOUT]. ");
            sb.Append("Default to [ACTION:NONE]. Only use STEPOUT if officer asked you to step out. Only use FLEE or FIGHT if seriously threatened or caught.");
            return sb.ToString();
        }

        private static void StartCustomKeyboardQuestion()
        {
            Ped target = FindTargetPed();
            if (target == null)
            {
                PoliceData.Notify("~y~[AI Chat]~w~ Move closer to a suspect, witness, or driver.");
                return;
            }
            _activeKeyboardPed = target;
            _keyboardOpen = true;
            // On iPad, tap the Dictation microphone icon on the keyboard to speak your question!
            Function.Call((Hash)HASH_DISPLAY_KEYBOARD, 1, "FMMC_KEY_TIP8", "", "", "", "", "", 120);
        }

        public static void TestConnection()
        {
            _cachedKey = null;
            string key = LoadApiKey();
            if (string.IsNullOrEmpty(key))
            {
                PoliceData.Notify("~r~[AI Chat]~w~ Missing gemini_key.txt in scripts/BlueLineLSPDFR/");
                return;
            }
            lock (_lock)
            {
                if (_requestInFlight) { PoliceData.Notify("~y~[AI Chat]~w~ Request already running..."); return; }
                _requestInFlight = true;
                _pendingIsTest = true;
            }
            PoliceData.Notify("~b~[AI Chat]~w~ Testing Gemini HTTPS connection...");

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                string reply = CallGeminiWithFallback(key,
                    "Reply with just: ONLINE AND READY [MOOD:CALM] [ACTION:NONE]",
                    "Officer: radio check", out err);
                lock (_lock)
                {
                    _pendingReplyPed = null;
                    _pendingQuestion = null;
                    _pendingReplyText = reply;
                    _pendingError = err;
                    _requestInFlight = false;
                }
            });
        }

        public static void AskPed(Ped target, string officerLine)
        {
            if (target == null || !target.Exists() || target.IsDead)
            {
                PoliceData.Notify("~y~[AI Chat]~w~ Move closer to a suspect, witness, or driver.");
                return;
            }
            string key = LoadApiKey();
            if (string.IsNullOrEmpty(key))
            {
                PoliceData.Notify("~r~[AI Chat]~w~ Save your key in scripts/gemini_key.txt");
                return;
            }
            lock (_lock)
            {
                if (_requestInFlight)
                {
                    PoliceData.Notify("~y~[AI Chat]~w~ Waiting for previous reply...");
                    return;
                }
                _requestInFlight = true;
                _pendingIsTest = false;
            }

            _lastSpokenPed = target;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(target);
            PoliceData.LastInspectedPed = rec;

            // CRITICAL: NEVER call TASK_TURN_PED_TO_FACE_ENTITY on a ped inside a car (that forces them to exit!)
            if (target.IsInVehicle())
            {
                target.BlockPermanentEvents = true;
                if (target.CurrentVehicle != null && target.CurrentVehicle.Exists())
                    Function.Call(Hash.ROLL_DOWN_WINDOW, target.CurrentVehicle.Handle, 0);
            }
            else if (!SuspectAndEvidence.IsCuffed(target))
            {
                target.BlockPermanentEvents = true;
                Function.Call((Hash)HASH_TASK_TURN_PED_TO_FACE_ENTITY, target.Handle, Game.Player.Character.Handle, 1200);
            }

            List<string> hist;
            if (!_history.TryGetValue(target.Handle, out hist))
            {
                hist = new List<string>();
                _history[target.Handle] = hist;
            }
            hist.Add("Officer: " + officerLine);
            if (hist.Count > 10) hist.RemoveRange(0, hist.Count - 10);

            string sysPrompt = BuildSystemPrompt(target, rec, officerLine);
            string conversation = string.Join("\n", hist.ToArray());

            // LSPatrol-style live dialogue subtitle while waiting for reply
            PoliceData.Subtitle("~b~Officer:~w~ " + officerLine + "~n~~c~" + rec.FullName + ": ...~w~", 5000);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                string reply = CallGeminiWithFallback(key, sysPrompt, conversation, out err);
                lock (_lock)
                {
                    _pendingReplyPed = target;
                    _pendingQuestion = officerLine;
                    _pendingReplyText = reply;
                    _pendingError = err;
                    _requestInFlight = false;
                }
            });
        }

        public static void TickSlow()
        {
            if (_keyboardOpen)
            {
                int status = Function.Call<int>((Hash)HASH_UPDATE_KEYBOARD);
                if (status == 1)
                {
                    _keyboardOpen = false;
                    string typed = Function.Call<string>((Hash)HASH_GET_KEYBOARD_RESULT);
                    Ped t = _activeKeyboardPed;
                    _activeKeyboardPed = null;
                    if (!string.IsNullOrWhiteSpace(typed) && t != null && t.Exists())
                        AskPed(t, typed.Trim());
                }
                else if (status == 2 || status == 3)
                {
                    _keyboardOpen = false;
                    _activeKeyboardPed = null;
                }
            }

            string reply = null;
            string question = null;
            string err = null;
            Ped target = null;
            bool isTest = false;

            lock (_lock)
            {
                if (_pendingReplyText != null || _pendingError != null)
                {
                    reply = _pendingReplyText;
                    question = _pendingQuestion;
                    err = _pendingError;
                    target = _pendingReplyPed;
                    isTest = _pendingIsTest;
                    _pendingReplyText = null;
                    _pendingQuestion = null;
                    _pendingError = null;
                    _pendingReplyPed = null;
                }
            }

            if (err != null)
            {
                PoliceData.Notify("~r~[AI Error]~w~ " + err);
                return;
            }
            if (reply == null) return;

            if (isTest)
            {
                PoliceData.PlayRadioAck();
                PoliceData.Notify("~g~[AI Chat]~w~ Connected! Gemini replied: " + StripTags(reply));
                return;
            }

            if (target == null || !target.Exists() || target.IsDead) return;

            string mood = ExtractTag(reply, "MOOD");
            string action = ExtractTag(reply, "ACTION");
            string clean = StripTags(reply).Trim();
            if (clean.StartsWith("\"") && clean.EndsWith("\"") && clean.Length > 2)
                clean = clean.Substring(1, clean.Length - 2).Trim();

            List<string> hist;
            if (_history.TryGetValue(target.Handle, out hist))
                hist.Add("Subject: " + clean);

            PedRecord rec = PoliceData.GetOrCreatePedRecord(target);
            string color = mood == "ANGRY" ? "~r~" : (mood == "SCARED" || mood == "NERVOUS" ? "~y~" : "~g~");

            // LSPatrol-style TWO-LINE written dialogue subtitle (keeps both question + answer visible!)
            string qText = string.IsNullOrEmpty(question) ? "" : ("~b~Officer:~w~ " + question + "~n~");
            PoliceData.Subtitle(qText + color + rec.FullName + ":~w~ " + clean, 10000);

            PlayMoodVoice(target, mood);

            // Auto-show photo ID card if officer asked for ID and subject cooperated!
            if (!string.IsNullOrEmpty(question) && IsAskingForId(question) && action != "FLEE" && action != "FIGHT" && mood != "ANGRY")
            {
                VehicleRecord vrec = (target.IsInVehicle() && target.CurrentVehicle != null && target.CurrentVehicle.Exists())
                    ? PoliceData.GetOrCreateVehicleRecord(target.CurrentVehicle, target)
                    : TrafficStopAndALPR.TargetVehicleRec;
                UiRenderer.ShowDocuments(rec, vrec, 10000);
            }

            // Guard against random over-reactions on polite greetings / ID checks
            if (!string.IsNullOrEmpty(question) && IsSimpleGreetingOrIdCheck(question) && !rec.WillFleeOrFight)
                action = "NONE";

            ApplyAiAction(target, rec, action, question);
        }

        private static void PlayMoodVoice(Ped p, string mood)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            string speech = "GENERIC_HI";
            if (mood == "ANGRY") speech = "GENERIC_CURSE_MED";
            else if (mood == "SCARED" || mood == "NERVOUS") speech = "GENERIC_FRIGHTENED_MED";
            else if (mood == "CALM") speech = "GENERIC_THANKS";
            Function.Call((Hash)HASH_PLAY_AMBIENT_SPEECH, p.Handle, speech, "SPEECH_PARAMS_FORCE_NORMAL");
        }

        private static void ApplyAiAction(Ped target, PedRecord rec, string action, string question)
        {
            if (SuspectAndEvidence.IsCuffed(target) || target.IsDead) return;

            if (action == "STEPOUT" || (!string.IsNullOrEmpty(question) && IsAskingToStepOut(question) && action != "FLEE" && action != "FIGHT"))
            {
                if (target.IsInVehicle())
                {
                    target.BlockPermanentEvents = true;
                    target.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                }
            }
            else if (action == "SURRENDER")
            {
                // Only put hands up if standing — never pull a calm driver out of their car!
                if (!target.IsInVehicle())
                {
                    target.BlockPermanentEvents = true;
                    Function.Call(Hash.TASK_HANDS_UP, target.Handle, 25000, Game.Player.Character.Handle, -1, false);
                    PoliceData.Notify("~g~[AI]~w~ " + rec.FullName + " put their hands up.");
                }
            }
            else if (action == "FLEE")
            {
                target.BlockPermanentEvents = false;
                if (target.IsInVehicle() && target.CurrentVehicle != null && target.CurrentVehicle.Exists())
                {
                    TrafficStopAndALPR.TargetVehicle = target.CurrentVehicle;
                    TrafficStopAndALPR.TargetDriver = target;
                    TrafficStopAndALPR.EscalateToPursuit(rec.FullName + " fled!");
                }
                else
                {
                    target.Task.FleeFrom(Game.Player.Character);
                    PartnerAndBackup.RedirectBackupToPursuit(target);
                }
            }
            else if (action == "FIGHT")
            {
                target.BlockPermanentEvents = false;
                if (target.IsInVehicle()) target.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                if (rec.IsArmed && rec.HiddenWeapon != WeaponHash.Unarmed)
                    target.Weapons.Give(rec.HiddenWeapon, 90, true, true);
                Function.Call(Hash.TASK_COMBAT_PED, target.Handle, Game.Player.Character.Handle, 0, 16);
                PoliceData.Notify("~r~[AI]~w~ " + rec.FullName + " became hostile!");
            }
        }

        private static string CallGeminiWithFallback(string key, string sysPrompt, string userText, out string error)
        {
            string res = CallGemini(key, DEFAULT_MODEL, sysPrompt, userText, out error);
            if (res != null) return res;
            string err2;
            string res2 = CallGemini(key, FALLBACK_MODEL, sysPrompt, userText, out err2);
            if (res2 != null) { error = null; return res2; }
            error = err2 ?? error;
            return null;
        }

        private static string CallGemini(string key, string model, string sysPrompt, string userText, out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + model + ":generateContent";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Headers.Add("x-goog-api-key", key);
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;

                string body = "{"
                    + "\"system_instruction\":{\"parts\":[{\"text\":\"" + JsonEscape(sysPrompt) + "\"}]},"
                    + "\"contents\":[{\"parts\":[{\"text\":\"" + JsonEscape(userText) + "\"}]}],"
                    + "\"generationConfig\":{\"maxOutputTokens\":250,\"temperature\":0.7}"
                    + "}";

                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentLength = bytes.Length;
                using (Stream rs = req.GetRequestStream())
                    rs.Write(bytes, 0, bytes.Length);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    string text = ExtractFirstTextFromGeminiJson(json);
                    if (string.IsNullOrEmpty(text))
                    {
                        error = "Empty response from Gemini.";
                        return null;
                    }
                    return text;
                }
            }
            catch (WebException wex)
            {
                string detail = wex.Message;
                try
                {
                    if (wex.Response != null)
                        using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream()))
                        {
                            string errBody = sr.ReadToEnd();
                            if (errBody.Length > 120) errBody = errBody.Substring(0, 120);
                            detail = ((int)((HttpWebResponse)wex.Response).StatusCode) + ": " + errBody;
                        }
                }
                catch { }
                error = detail;
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '\"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c >= ' ') sb.Append(c);
            }
            return sb.ToString();
        }

        private static string ExtractFirstTextFromGeminiJson(string json)
        {
            int candIdx = json.IndexOf("\"candidates\"");
            int searchFrom = candIdx >= 0 ? candIdx : 0;
            int keyIdx = json.IndexOf("\"text\"", searchFrom);
            if (keyIdx < 0) return null;
            int colon = json.IndexOf(':', keyIdx + 6);
            if (colon < 0) return null;
            int qStart = json.IndexOf('\"', colon + 1);
            if (qStart < 0) return null;

            StringBuilder sb = new StringBuilder();
            for (int i = qStart + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char n = json[++i];
                    if (n == 'n') sb.Append(' ');
                    else if (n == 'r') { }
                    else if (n == 't') sb.Append(' ');
                    else if (n == '\"') sb.Append('\"');
                    else if (n == '\\') sb.Append('\\');
                    else if (n == 'u' && i + 4 < json.Length)
                    {
                        string hex = json.Substring(i + 1, 4);
                        int code;
                        if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out code))
                            sb.Append((char)code);
                        i += 4;
                    }
                    else sb.Append(n);
                }
                else if (c == '\"') break;
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static string ExtractTag(string s, string tagName)
        {
            string prefix = "[" + tagName + ":";
            int start = s.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return "";
            start += prefix.Length;
            int end = s.IndexOf(']', start);
            if (end < 0) return "";
            return s.Substring(start, end - start).Trim().ToUpperInvariant();
        }

        private static string StripTags(string s)
        {
            StringBuilder sb = new StringBuilder();
            bool inBracket = false;
            foreach (char c in s)
            {
                if (c == '[') { inBracket = true; continue; }
                if (c == ']') { inBracket = false; continue; }
                if (!inBracket) sb.Append(c);
            }
            return sb.ToString();
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("AI RP Chat", "Live Gemini Dialogue");
            pool.Add(menu);

            NativeItem testBtn = new NativeItem("~b~Test AI Connection", "Verifies BlackPort HTTPS & API key.");
            testBtn.Activated += (s, e) => TestConnection();
            menu.Add(testBtn);

            NativeItem typeBtn = new NativeItem("~g~Custom Question (Mic/Keys)", "Tap iPad keyboard mic icon to talk.");
            typeBtn.Activated += (s, e) => { menu.Visible = false; StartCustomKeyboardQuestion(); };
            menu.Add(typeBtn);

            string[,] quickLines =
            {
                { "Greet / Can we talk?", "Hello, I'm an officer. Do you have a second to talk?" },
                { "Where coming / going?", "Where are you coming from and where are you headed?" },
                { "Ask for ID / License", "Can I see your driver's license or ID please?" },
                { "Been drinking tonight?", "Have you had anything to drink or use tonight?" },
                { "Anything illegal?", "Do you have anything illegal in your pockets or car?" },
                { "Why did 911 call?", "Do you know why someone called 911 about this?" },
                { "Step out of vehicle", "Please step out of the vehicle slowly for me." },
                { "Calm down & cooperate", "Please calm down and cooperate with me." }
            };

            for (int i = 0; i < quickLines.GetLength(0); i++)
            {
                string label = quickLines[i, 0];
                string fullLine = quickLines[i, 1];
                NativeItem qi = new NativeItem(label, fullLine);
                qi.Activated += (s, e) =>
                {
                    menu.Visible = false;
                    AskPed(FindTargetPed(), fullLine);
                };
                menu.Add(qi);
            }

            NativeItem clearMem = new NativeItem("Reset Conversation", "Switch ped / clear AI memory.");
            clearMem.Activated += (s, e) =>
            {
                _history.Clear();
                _lastSpokenPed = null;
                PoliceData.Notify("~y~[AI Chat]~w~ Cleared conversation memory.");
            };
            menu.Add(clearMem);

            return menu;
        }
    }
}
