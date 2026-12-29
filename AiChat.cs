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
        private static Ped _pendingReplyPed = null;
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
                && TrafficStopAndALPR.TargetDriver.Position.DistanceTo(me.Position) < 16f)
            {
                return TrafficStopAndALPR.TargetDriver;
            }

            // 2) Active callout suspect or witness if nearby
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

            // 3) Any nearby civilian
            foreach (Ped p in World.GetNearbyPeds(me.Position, 10f))
            {
                if (p == null || !p.Exists() || p == me || p.IsDead) continue;
                if (PartnerAndBackup.PartnerPed != null && p == PartnerAndBackup.PartnerPed) continue;
                float d = p.Position.DistanceTo(me.Position);
                if (d < bestDist) { bestDist = d; best = p; }
            }
            return best;
        }

        private static string BuildSystemPrompt(Ped target, PedRecord rec)
        {
            bool isWitness = Callouts.CallWitnesses.Contains(target);
            StringBuilder sb = new StringBuilder();
            sb.Append("You are roleplaying as a realistic civilian/suspect in GTA V police RP (Los Santos / Blaine County). ");
            sb.Append("Stay strictly in character. Reply in 1-2 short natural spoken sentences (max 35 words). No markdown, no quotes around the whole reply. ");
            sb.Append("Character details: Name=").Append(rec.FullName)
              .Append(", Gender=").Append(rec.Gender)
              .Append(", DOB=").Append(rec.DOB)
              .Append(", License=").Append(rec.License)
              .Append(", Warrant=").Append(rec.HasWarrant ? ("YES (" + rec.WarrantReason + ")") : "No")
              .Append(", Armed=").Append(rec.IsArmed ? "Yes (hidden)" : "No")
              .Append(", BAC=").Append(rec.BacLevel.ToString("0.00")).Append("%")
              .Append(", OralSwab=").Append(rec.OralSwabResult)
              .Append(", PriorHistory=").Append(rec.PriorHistory).Append(". ");

            if (rec.FoundItems.Count > 0)
            {
                sb.Append("Possessions: ");
                for (int i = 0; i < rec.FoundItems.Count; i++)
                {
                    if (i > 0) sb.Append("; ");
                    sb.Append(rec.FoundItems[i].Name);
                    if (rec.FoundItems[i].IsIllegal) sb.Append(" (ILLEGAL)");
                }
                sb.Append(". ");
            }

            if (isWitness)
                sb.Append("Role: You are the worried CALLER/WITNESS helping the police officer. ");
            else if (Callouts.ActiveType != CalloutType.None)
                sb.Append("Active 911 Callout: ").Append(Callouts.CallTitle).Append(" - ").Append(Callouts.CallDetails).Append(". ");
            else if (TrafficStopAndALPR.State != StopState.None && TrafficStopAndALPR.TargetDriver == target)
                sb.Append("Active Traffic Stop: Reason=").Append(TrafficStopAndALPR.StopReason).Append(". ");

            sb.Append("People can lie, get nervous, be polite, apologize, act defensive, or sound drunk if BAC >= 0.08. ");
            sb.Append("At the VERY END of your reply, append exactly one mood tag and one action tag like: ");
            sb.Append("[MOOD:CALM] or [MOOD:NERVOUS] or [MOOD:ANGRY] or [MOOD:SCARED] ");
            sb.Append("and [ACTION:NONE] or [ACTION:SURRENDER] or [ACTION:FLEE] or [ACTION:FIGHT]. ");
            sb.Append("Use FLEE/FIGHT only if pushed hard, caught red-handed, or heavily hostile.");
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
                PoliceData.Notify("~y~[AI Chat]~w~ No valid subject nearby.");
                return;
            }
            string key = LoadApiKey();
            if (string.IsNullOrEmpty(key))
            {
                PoliceData.Notify("~r~[AI Chat]~w~ Save your key in scripts/BlueLineLSPDFR/gemini_key.txt");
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

            PedRecord rec = PoliceData.GetOrCreatePedRecord(target);
            PoliceData.LastInspectedPed = rec;

            List<string> hist;
            if (!_history.TryGetValue(target.Handle, out hist))
            {
                hist = new List<string>();
                _history[target.Handle] = hist;
            }
            hist.Add("Officer: " + officerLine);
            if (hist.Count > 10) hist.RemoveRange(0, hist.Count - 10);

            string sysPrompt = BuildSystemPrompt(target, rec);
            string conversation = string.Join("\n", hist.ToArray());

            Function.Call((Hash)HASH_TASK_TURN_PED_TO_FACE_ENTITY, target.Handle, Game.Player.Character.Handle, 1200);
            PoliceData.Subtitle("~b~Officer:~w~ \"" + officerLine + "\"", 3000);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                string reply = CallGeminiWithFallback(key, sysPrompt, conversation, out err);
                lock (_lock)
                {
                    _pendingReplyPed = target;
                    _pendingReplyText = reply;
                    _pendingError = err;
                    _requestInFlight = false;
                }
            });
        }

        public static void TickSlow()
        {
            // Poll iPad / on-screen keyboard result without blocking frames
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
            string err = null;
            Ped target = null;
            bool isTest = false;

            lock (_lock)
            {
                if (_pendingReplyText != null || _pendingError != null)
                {
                    reply = _pendingReplyText;
                    err = _pendingError;
                    target = _pendingReplyPed;
                    isTest = _pendingIsTest;
                    _pendingReplyText = null;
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

            List<string> hist;
            if (_history.TryGetValue(target.Handle, out hist))
                hist.Add("Subject: " + clean);

            PedRecord rec = PoliceData.GetOrCreatePedRecord(target);
            string color = mood == "ANGRY" ? "~r~" : (mood == "SCARED" || mood == "NERVOUS" ? "~y~" : "~w~");
            PoliceData.Subtitle(color + rec.FullName + ":~w~ \"" + clean + "\"", 6500);

            PlayMoodVoice(target, mood);
            ApplyAiAction(target, rec, action);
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

        private static void ApplyAiAction(Ped target, PedRecord rec, string action)
        {
            if (SuspectAndEvidence.IsCuffed(target) || target.IsDead) return;
            if (action == "SURRENDER")
            {
                target.BlockPermanentEvents = true;
                Function.Call(Hash.TASK_HANDS_UP, target.Handle, 25000, Game.Player.Character.Handle, -1, false);
                PoliceData.Notify("~g~[AI]~w~ " + rec.FullName + " surrendered!");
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
            // Fallback to gemini-3.1-flash-lite if default model fails/404s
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
                // TLS 1.2 (3072) for modern HTTPS endpoints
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
                    + "\"generationConfig\":{\"maxOutputTokens\":120,\"temperature\":0.9}"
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
            NativeMenu menu = new NativeMenu("AI RP Chat", "Live Gemini Ped Conversations");
            pool.Add(menu);

            NativeItem testBtn = new NativeItem("~b~Test AI Connection", "Verifies BlackPort HTTPS & API key.");
            testBtn.Activated += (s, e) => TestConnection();
            menu.Add(testBtn);

            NativeItem typeBtn = new NativeItem("~g~Ask Custom Question (Keyboard/Mic)", "Tap iPad keyboard mic icon to talk!");
            typeBtn.Activated += (s, e) => { menu.Visible = false; StartCustomKeyboardQuestion(); };
            menu.Add(typeBtn);

            string[] quickLines =
            {
                "Hello, I'm an officer. Can we talk for a second?",
                "Where are you coming from and heading to?",
                "Do you have your ID or license on you?",
                "Have you had anything to drink or use tonight?",
                "Anything illegal in your pockets or vehicle?",
                "Why did someone call 911 on you?",
                "Step out slowly and keep your hands where I can see them.",
                "Calm down and cooperate with me so we can sort this out."
            };

            foreach (string line in quickLines)
            {
                string captured = line;
                string label = line.Length > 34 ? line.Substring(0, 34) + "..." : line;
                NativeItem qi = new NativeItem(label, line);
                qi.Activated += (s, e) =>
                {
                    menu.Visible = false;
                    AskPed(FindTargetPed(), captured);
                };
                menu.Add(qi);
            }

            NativeItem clearMem = new NativeItem("Reset AI Memory", "Clears conversation history.");
            clearMem.Activated += (s, e) =>
            {
                _history.Clear();
                PoliceData.Notify("~y~[AI Chat]~w~ Cleared conversation memory.");
            };
            menu.Add(clearMem);

            return menu;
        }
    }
}
