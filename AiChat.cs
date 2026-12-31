using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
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
        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint dwFlags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hWaveOut);

        [DllImport("winmm.dll")]
        private static extern int waveInGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr hWaveIn, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint dwFlags);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hWaveIn);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hWaveIn);

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        private class RadioJob
        {
            public string CacheKey;
            public string FallbackCacheKey;
            public string SpokenText;
            public string VoiceName;
            public bool UseCache;
            public string HudSpeaker;
            public string HudColor;
            public string HudText;
            public string HudOfficer;
            public bool ShowHud = true;
            public bool ApplyRadioFilter = true;
        }

        private const ulong HASH_PLAY_AMBIENT_SPEECH = 0x8E04FEDD28D42462;
        private const ulong HASH_DISPLAY_KEYBOARD = 0x00DC833F2568DBF6;
        private const ulong HASH_UPDATE_KEYBOARD = 0x0CF2B696BBF945AE;
        private const ulong HASH_GET_KEYBOARD_RESULT = 0x8362B09B91893647;
        private const ulong HASH_TASK_TURN_PED_TO_FACE_ENTITY = 0x5AD23D40115353AC;

        private const ulong HASH_DRAW_RECT = 0x3A618A217E5154F0;
        private const ulong HASH_SET_TEXT_FONT = 0x66E0276CC5F6B9DA;
        private const ulong HASH_SET_TEXT_SCALE = 0x07C837F9A01C34C9;
        private const ulong HASH_SET_TEXT_COLOUR = 0xBE6B23FFA53FB442;
        private const ulong HASH_SET_TEXT_OUTLINE = 0x2513DFB0FB8400FE;
        private const ulong HASH_SET_TEXT_CENTRE = 0xC02F4DBFB51D988B;
        private const ulong HASH_BEGIN_DISPLAY_TEXT = 0x25FBB336DF1804CB;
        private const ulong HASH_ADD_TEXT_COMP = 0x6C188BE134E074AA;
        private const ulong HASH_END_DISPLAY_TEXT = 0xCD015E5BB0D96A57;

        private const string DEFAULT_MODEL = "gemini-3.5-flash-lite";
        private const string FALLBACK_MODEL = "gemini-3.1-flash-lite";
        private const string TTS_MODEL_PRIMARY = "gemini-3.8-flash-lite-tts";
        private const string TTS_MODEL_FALLBACK = "gemini-3.8-flash-tts";

        private static readonly string[] KeyPaths =
        {
            @"scripts\BlueLineLSPDFR\gemini_key.txt",
            @"scripts\gemini_key.txt",
            @"mods\scripthook\scripts\BlueLineLSPDFR\gemini_key.txt",
            @"mods\scripthook\scripts\gemini_key.txt"
        };

        public static bool RadioVoiceEnabled = true;
        public static bool PedVoiceTtsEnabled = false;
        public static bool SuppressRadio = false;
        public static volatile bool TriggerOfficerRadioAnim = false;

        private static readonly object _lock = new object();
        private static bool _requestInFlight = false;
        private static bool _preCaching = false;
        private static bool _micTesting = false;
        private static bool _keyboardOpen = false;
        private static Ped _activeKeyboardPed = null;
        private static Ped _lastSpokenPed = null;

        private static Ped _pendingReplyPed = null;
        private static string _pendingQuestion = null;
        private static string _pendingReplyText = null;
        private static string _pendingError = null;
        private static bool _pendingIsTest = false;

        private static string _pendingHudOff = null;
        private static string _pendingHudSpk = null;
        private static string _pendingHudClr = null;
        private static string _pendingHudTxt = null;
        private static string _pendingNotify = null;

        private static readonly Queue<RadioJob> _radioQueue = new Queue<RadioJob>();
        private static readonly AutoResetEvent _radioWake = new AutoResetEvent(false);
        private static bool _radioWorkerStarted = false;

        private static string _cardLineOfficer = "";
        private static string _cardLineSubjectA = "";
        private static string _cardLineSubjectB = "";
        private static string _cardSubjectLabel = "";
        private static int _cardHideAtMs = 0;

        private static readonly Dictionary<int, List<string>> _history = new Dictionary<int, List<string>>();
        private static string _cachedKey = null;

        public static Action OpenStopMenuAction = null;
        public static Action OpenSuspectMenuAction = null;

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

        private static string GetCacheDir()
        {
            string dir = @"scripts\radio_cache";
            try
            {
                if (File.Exists(@"scripts\gemini_key.txt")) dir = @"scripts\radio_cache";
                else if (File.Exists(@"mods\scripthook\scripts\gemini_key.txt")) dir = @"mods\scripthook\scripts\radio_cache";
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        public static void TestMicWaveIn()
        {
            if (_micTesting) { PoliceData.Notify("~y~[Mic Test]~w~ Already recording..."); return; }
            _micTesting = true;
            TriggerOfficerRadioAnim = true;
            ShowDialogueCard("Speak into your iPad mic for 3 seconds!", "Mic Test", "~y~", "Recording now...", 5000);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int devs = -1;
                int openRes = -1;
                int usedRate = 0;
                int startRes = -1;
                int recorded = 0;
                int peak = 0;
                byte[] wavBytes = null;
                string extraErr = "";

                try
                {
                    devs = waveInGetNumDevs();
                    IntPtr hWi = IntPtr.Zero;
                    int[] rates = { 16000, 24000, 44100 };

                    foreach (int rate in rates)
                    {
                        WAVEFORMATEX fmt = new WAVEFORMATEX
                        {
                            wFormatTag = 1,
                            nChannels = 1,
                            nSamplesPerSec = (uint)rate,
                            nAvgBytesPerSec = (uint)(rate * 2),
                            nBlockAlign = 2,
                            wBitsPerSample = 16,
                            cbSize = 0
                        };
                        openRes = waveInOpen(out hWi, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
                        if (openRes == 0 && hWi != IntPtr.Zero)
                        {
                            usedRate = rate;
                            break;
                        }
                    }

                    if (openRes == 0 && hWi != IntPtr.Zero && usedRate > 0)
                    {
                        int bufLen = usedRate * 2 * 3; // 3 seconds
                        byte[] pcm = new byte[bufLen];
                        GCHandle pcmPin = GCHandle.Alloc(pcm, GCHandleType.Pinned);
                        IntPtr pHdr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
                        try
                        {
                            WAVEHDR hdr = new WAVEHDR
                            {
                                lpData = pcmPin.AddrOfPinnedObject(),
                                dwBufferLength = (uint)bufLen,
                                dwBytesRecorded = 0,
                                dwFlags = 0,
                                dwLoops = 0
                            };
                            Marshal.StructureToPtr(hdr, pHdr, false);

                            int prep = waveInPrepareHeader(hWi, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));
                            int add = prep == 0 ? waveInAddBuffer(hWi, pHdr, Marshal.SizeOf(typeof(WAVEHDR))) : prep;
                            startRes = add == 0 ? waveInStart(hWi) : add;

                            if (startRes == 0)
                                Thread.Sleep(3100);

                            waveInStop(hWi);
                            waveInReset(hWi);

                            WAVEHDR hdrBack = (WAVEHDR)Marshal.PtrToStructure(pHdr, typeof(WAVEHDR));
                            recorded = (int)Math.Min((uint)bufLen, hdrBack.dwBytesRecorded);
                            waveInUnprepareHeader(hWi, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));

                            if (recorded > 100)
                            {
                                byte[] trimPcm = new byte[recorded];
                                Buffer.BlockCopy(pcm, 0, trimPcm, 0, recorded);
                                for (int i = 0; i + 1 < recorded; i += 2)
                                {
                                    int sample = Math.Abs((int)BitConverter.ToInt16(trimPcm, i));
                                    if (sample > peak) peak = sample;
                                }
                                wavBytes = BuildWavFromPcm(trimPcm, usedRate);
                                try { File.WriteAllBytes(Path.Combine(GetCacheDir(), "test_mic.wav"), wavBytes); } catch { }
                            }
                        }
                        finally
                        {
                            try { waveInClose(hWi); } catch { }
                            try { Marshal.FreeHGlobal(pHdr); } catch { }
                            try { pcmPin.Free(); } catch { }
                        }
                    }
                }
                catch (Exception ex)
                {
                    extraErr = ex.Message;
                }

                string debugLine = string.Format("devs={0} open={1}({2}Hz) start={3} bytes={4} peak={5}",
                    devs, openRes, usedRate, startRes, recorded, peak);
                if (!string.IsNullOrEmpty(extraErr)) debugLine += " err=" + extraErr;

                lock (_lock)
                {
                    _pendingNotify = "~b~[Mic Debug]~w~ " + debugLine;
                    _pendingHudOff = "Mic Test: " + debugLine;
                    _pendingHudSpk = "Mic Status";
                    _pendingHudClr = peak > 200 ? "~g~" : "~y~";
                    _pendingHudTxt = peak > 200 ? "Voice detected! Sending to Gemini..." : "No loud voice captured yet.";
                }

                if (wavBytes != null && peak > 200)
                {
                    string key = LoadApiKey();
                    if (!string.IsNullOrEmpty(key))
                    {
                        string gErr;
                        string heard = CallGeminiAudioTranscribe(key, wavBytes, out gErr);
                        lock (_lock)
                        {
                            _pendingHudOff = "iPad Mic (" + usedRate + "Hz, peak " + peak + ")";
                            _pendingHudSpk = "Gemini Heard";
                            _pendingHudClr = heard != null ? "~g~" : "~r~";
                            _pendingHudTxt = heard ?? ("Error: " + gErr);
                        }
                    }
                }

                _micTesting = false;
            });
        }

        private static string CallGeminiAudioTranscribe(string key, byte[] wavBytes, out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + DEFAULT_MODEL + ":generateContent";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Headers.Add("x-goog-api-key", key);
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;

                string b64 = Convert.ToBase64String(wavBytes);
                string body = "{\"contents\":[{\"parts\":["
                    + "{\"text\":\"Transcribe exactly what the speaker said in plain text. If only silence/static, reply SILENT.\"},"
                    + "{\"inlineData\":{\"mimeType\":\"audio/wav\",\"data\":\"" + b64 + "\"}}"
                    + "]}],\"generationConfig\":{\"maxOutputTokens\":60,\"temperature\":0.1}}";

                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentLength = bytes.Length;
                using (Stream rs = req.GetRequestStream())
                    rs.Write(bytes, 0, bytes.Length);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    string txt = ExtractFirstTextFromGeminiJson(json);
                    if (string.IsNullOrEmpty(txt)) { error = "Empty transcript"; return null; }
                    return txt.Trim();
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private static void EnsureRadioWorker()
        {
            if (_radioWorkerStarted) return;
            _radioWorkerStarted = true;
            Thread t = new Thread(RadioWorkerLoop) { IsBackground = true };
            t.Start();
        }

        private static void RadioWorkerLoop()
        {
            while (true)
            {
                RadioJob job = null;
                lock (_lock)
                {
                    if (_radioQueue.Count > 0)
                        job = _radioQueue.Dequeue();
                }

                if (job == null)
                {
                    _radioWake.WaitOne(500);
                    continue;
                }

                try
                {
                    string key = LoadApiKey();
                    if (string.IsNullOrEmpty(key)) continue;

                    string cacheDir = GetCacheDir();
                    string filePath = Path.Combine(cacheDir, job.CacheKey + ".wav");
                    byte[] wav = null;

                    if (job.UseCache && File.Exists(filePath))
                    {
                        wav = File.ReadAllBytes(filePath);
                    }
                    else
                    {
                        string err;
                        wav = CallGeminiTtsWithFallback(key, job.SpokenText, job.VoiceName, job.ApplyRadioFilter, out err);
                        if (wav != null)
                        {
                            try { File.WriteAllBytes(filePath, wav); } catch { }
                        }
                        else if (!string.IsNullOrEmpty(job.FallbackCacheKey))
                        {
                            string fbPath = Path.Combine(cacheDir, job.FallbackCacheKey + ".wav");
                            if (File.Exists(fbPath))
                                wav = File.ReadAllBytes(fbPath);
                        }
                    }

                    if (wav != null)
                    {
                        if (job.ShowHud)
                        {
                            lock (_lock)
                            {
                                _pendingHudOff = job.HudOfficer;
                                _pendingHudSpk = job.HudSpeaker;
                                _pendingHudClr = job.HudColor;
                                _pendingHudTxt = job.HudText;
                            }
                        }
                        PlayWavSyncWaveOut(wav);
                        Thread.Sleep(150);
                    }
                }
                catch { }
            }
        }

        private static void PlayWavSyncWaveOut(byte[] wavBytes)
        {
            if (wavBytes == null || wavBytes.Length <= 44) return;

            int sampleRate = BitConverter.ToInt32(wavBytes, 24);
            int byteRate = BitConverter.ToInt32(wavBytes, 28);
            short channels = BitConverter.ToInt16(wavBytes, 22);
            short bits = BitConverter.ToInt16(wavBytes, 34);
            if (sampleRate <= 0) sampleRate = 24000;
            if (byteRate <= 0) byteRate = sampleRate * 2;
            if (channels <= 0) channels = 1;
            if (bits <= 0) bits = 16;

            int pcmLen = wavBytes.Length - 44;
            byte[] pcm = new byte[pcmLen];
            Buffer.BlockCopy(wavBytes, 44, pcm, 0, pcmLen);

            WAVEFORMATEX fmt = new WAVEFORMATEX
            {
                wFormatTag = 1,
                nChannels = (ushort)channels,
                nSamplesPerSec = (uint)sampleRate,
                nAvgBytesPerSec = (uint)byteRate,
                nBlockAlign = (ushort)((channels * bits) / 8),
                wBitsPerSample = (ushort)bits,
                cbSize = 0
            };

            IntPtr hWo;
            int woOpen = waveOutOpen(out hWo, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
            if (woOpen != 0 || hWo == IntPtr.Zero) return;

            GCHandle pcmPin = GCHandle.Alloc(pcm, GCHandleType.Pinned);
            IntPtr pHdr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
            try
            {
                WAVEHDR hdr = new WAVEHDR
                {
                    lpData = pcmPin.AddrOfPinnedObject(),
                    dwBufferLength = (uint)pcmLen,
                    dwFlags = 0,
                    dwLoops = 0
                };
                Marshal.StructureToPtr(hdr, pHdr, false);

                if (waveOutPrepareHeader(hWo, pHdr, Marshal.SizeOf(typeof(WAVEHDR))) == 0)
                {
                    if (waveOutWrite(hWo, pHdr, Marshal.SizeOf(typeof(WAVEHDR))) == 0)
                    {
                        int durationMs = (int)Math.Min(15000, Math.Max(550, (pcmLen * 1000L) / byteRate));
                        Thread.Sleep(durationMs + 120);
                    }
                    waveOutUnprepareHeader(hWo, pHdr, Marshal.SizeOf(typeof(WAVEHDR)));
                }
            }
            finally
            {
                try { waveOutClose(hWo); } catch { }
                try { Marshal.FreeHGlobal(pHdr); } catch { }
                try { pcmPin.Free(); } catch { }
            }
        }

        public static void PlayRadioExchange(string cacheKeyPrefix, string officerSpoken, string dispatchSpoken,
            string officerHud, string dispatchHud, bool useCache = true)
        {
            if (SuppressRadio) return;
            TriggerOfficerRadioAnim = true;
            if (!RadioVoiceEnabled) return;
            if (string.IsNullOrEmpty(LoadApiKey())) return;

            EnsureRadioWorker();
            lock (_lock)
            {
                if (_radioQueue.Count > 4) return;
                _radioQueue.Enqueue(new RadioJob
                {
                    CacheKey = cacheKeyPrefix + "_off",
                    SpokenText = officerSpoken,
                    VoiceName = "Charon",
                    UseCache = useCache,
                    HudOfficer = officerHud,
                    HudSpeaker = "Dispatch",
                    HudColor = "~b~",
                    HudText = "..."
                });
                _radioQueue.Enqueue(new RadioJob
                {
                    CacheKey = cacheKeyPrefix + "_disp",
                    FallbackCacheKey = "fallback_ack",
                    SpokenText = dispatchSpoken,
                    VoiceName = "Kore",
                    UseCache = useCache,
                    HudOfficer = officerHud,
                    HudSpeaker = "Dispatch",
                    HudColor = "~g~",
                    HudText = dispatchHud
                });
            }
            _radioWake.Set();
        }

        public static void PlayDispatchOnly(string cacheKey, string dispatchSpoken, string titleHud, string dispatchHud,
            bool useCache = true, string fallbackKey = "fallback_callout")
        {
            if (!RadioVoiceEnabled || SuppressRadio) return;
            if (string.IsNullOrEmpty(LoadApiKey())) return;

            EnsureRadioWorker();
            lock (_lock)
            {
                if (_radioQueue.Count > 4) return;
                _radioQueue.Enqueue(new RadioJob
                {
                    CacheKey = cacheKey,
                    FallbackCacheKey = fallbackKey,
                    SpokenText = dispatchSpoken,
                    VoiceName = "Kore",
                    UseCache = useCache,
                    HudOfficer = titleHud,
                    HudSpeaker = "Dispatch",
                    HudColor = "~b~",
                    HudText = dispatchHud
                });
            }
            _radioWake.Set();
        }

        private static void EnqueuePedVoice(bool isFemale, string spokenText)
        {
            if (!PedVoiceTtsEnabled || string.IsNullOrEmpty(spokenText)) return;
            if (string.IsNullOrEmpty(LoadApiKey())) return;

            EnsureRadioWorker();
            lock (_lock)
            {
                if (_radioQueue.Count > 2) return;
                _radioQueue.Enqueue(new RadioJob
                {
                    CacheKey = "last_ped_reply",
                    SpokenText = spokenText,
                    VoiceName = isFemale ? "Aoede" : "Puck",
                    UseCache = false,
                    ShowHud = false,
                    ApplyRadioFilter = false
                });
            }
            _radioWake.Set();
        }

        public static void PreCacheRadioVoices()
        {
            string key = LoadApiKey();
            if (string.IsNullOrEmpty(key)) { PoliceData.Notify("~r~[Radio]~w~ Missing gemini_key.txt"); return; }
            if (_preCaching) { PoliceData.Notify("~y~[Radio]~w~ Already caching voices..."); return; }
            _preCaching = true;
            PoliceData.Notify("~b~[Radio]~w~ Caching core clips slowly (respecting 3/min free limit)...");

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string[,] clips =
                {
                    { "fallback_callout", "Kore", "Attention Sam forty-four, check your dispatch terminal for a new nine-one-one call." },
                    { "fallback_ack", "Kore", "Copy Sam forty-four, ten-four." },
                    { "duty_1041_off", "Charon", "Dispatch, show me Sam forty-four, ten forty-one, available for calls." },
                    { "duty_1041_disp", "Kore", "Copy Sam forty-four, showing you ten forty-one, available." },
                    { "bk_lspd_3_disp", "Kore", "Copy Sam forty-four, LSPD unit en route Code Three." },
                    { "pursuit_99_disp", "Kore", "Copy Sam forty-four, all units be advised, pursuit in progress!" }
                };

                string dir = GetCacheDir();
                int built = 0;
                for (int i = 0; i < clips.GetLength(0); i++)
                {
                    string path = Path.Combine(dir, clips[i, 0] + ".wav");
                    if (File.Exists(path)) continue;
                    string err;
                    byte[] wav = CallGeminiTtsWithFallback(key, clips[i, 2], clips[i, 1], true, out err);
                    if (wav != null)
                    {
                        try { File.WriteAllBytes(path, wav); built++; } catch { }
                    }
                    else if (err != null && err.Contains("429"))
                    {
                        lock (_lock) { _pendingNotify = "~y~[Radio]~w~ Free TTS limit hit after " + built + " clips. Try remaining later."; }
                        break;
                    }
                    Thread.Sleep(21000);
                }
                _preCaching = false;
                if (built > 0) lock (_lock) { _pendingNotify = "~g~[Radio]~w~ Cached " + built + " instant voice clips!"; }
            });
        }

        public static void TestRadioVoice()
        {
            _cachedKey = null;
            if (string.IsNullOrEmpty(LoadApiKey()))
            {
                PoliceData.Notify("~r~[Radio Voice]~w~ Missing gemini_key.txt in scripts/");
                return;
            }
            PlayRadioExchange(
                "duty_1041",
                "Dispatch, show me Sam forty-four, ten forty-one, available for calls.",
                "Copy Sam forty-four, showing you ten forty-one, available.",
                "Dispatch, show me SAM-44 10-41.",
                "Copy SAM-44, showing you 10-41, available.",
                true);
        }

        public static void ShowDialogueCard(string officerLine, string subjectName, string subjectColor, string subjectText, int durationMs)
        {
            _cardLineOfficer = ClampLine("~b~Officer:~w~ " + (officerLine ?? ""), 92);
            _cardSubjectLabel = subjectColor + subjectName + ":~w~ ";
            string body = (subjectText ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            while (body.Contains("  ")) body = body.Replace("  ", " ");

            int maxFirst = Math.Max(20, 82 - subjectName.Length);
            if (body.Length <= maxFirst)
            {
                _cardLineSubjectA = _cardSubjectLabel + body;
                _cardLineSubjectB = "";
            }
            else
            {
                int cut = body.LastIndexOf(' ', Math.Min(maxFirst, body.Length - 1));
                if (cut < 15) cut = maxFirst;
                _cardLineSubjectA = _cardSubjectLabel + body.Substring(0, cut).Trim();
                string rest = body.Substring(cut).Trim();
                _cardLineSubjectB = ClampLine("~w~" + rest, 90);
            }
            _cardHideAtMs = Game.GameTime + durationMs;
        }

        private static string ClampLine(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= maxLen) return s;
            return s.Substring(0, maxLen - 3) + "...";
        }

        private static void DrawTextLine(string text, float x, float y, float scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            Function.Call((Hash)HASH_SET_TEXT_FONT, 0);
            Function.Call((Hash)HASH_SET_TEXT_SCALE, 0.0f, scale);
            Function.Call((Hash)HASH_SET_TEXT_COLOUR, 255, 255, 255, 255);
            Function.Call((Hash)HASH_SET_TEXT_CENTRE, false);
            Function.Call((Hash)HASH_SET_TEXT_OUTLINE);
            Function.Call((Hash)HASH_BEGIN_DISPLAY_TEXT, "STRING");
            Function.Call((Hash)HASH_ADD_TEXT_COMP, text);
            Function.Call((Hash)HASH_END_DISPLAY_TEXT, x, y);
        }

        public static void DrawDialogueHud()
        {
            if (_cardHideAtMs <= 0 || Game.GameTime >= _cardHideAtMs) return;

            bool hasSecondLine = !string.IsNullOrEmpty(_cardLineSubjectB);
            float h = hasSecondLine ? 0.125f : 0.095f;
            float centerY = 0.855f;
            float topY = centerY - (h * 0.5f);

            Function.Call((Hash)HASH_DRAW_RECT, 0.50f, centerY, 0.56f, h, 10, 15, 26, 225);
            Function.Call((Hash)HASH_DRAW_RECT, 0.222f, centerY, 0.0045f, h, 59, 130, 246, 255);

            DrawTextLine(_cardLineOfficer, 0.232f, topY + 0.012f, 0.35f);
            DrawTextLine(_cardLineSubjectA, 0.232f, topY + 0.047f, 0.37f);
            if (hasSecondLine)
                DrawTextLine(_cardLineSubjectB, 0.232f, topY + 0.079f, 0.37f);
        }

        public static Ped FindTargetPed()
        {
            Ped me = Game.Player.Character;

            if (TrafficStopAndALPR.State != StopState.None
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead
                && TrafficStopAndALPR.TargetDriver.Position.DistanceTo(me.Position) < 14f)
            {
                return TrafficStopAndALPR.TargetDriver;
            }

            if (_lastSpokenPed != null && _lastSpokenPed.Exists() && !_lastSpokenPed.IsDead
                && _lastSpokenPed.Position.DistanceTo(me.Position) < 8f)
            {
                return _lastSpokenPed;
            }

            Ped best = null;
            float bestDist = 12f;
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

            bestDist = 6.5f;
            foreach (Ped p in World.GetNearbyPeds(me.Position, 6.5f))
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
            sb.Append("Reply in 1 or 2 short natural spoken sentences (max 28 words). Plain text only, no quotes, no markdown. ");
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
                sb.Append("Role: You are the 911 CALLER/WITNESS helping the police officer! Context: ").Append(Callouts.CurrentWitnessContext).Append(". ");
            else if (Callouts.ActiveType != CalloutType.None)
                sb.Append("Current 911 Callout: ").Append(Callouts.CallTitle).Append(" - ").Append(Callouts.CallDetails)
                  .Append(". Scene Context: ").Append(Callouts.CurrentSuspectContext).Append(". ");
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
            Function.Call((Hash)HASH_DISPLAY_KEYBOARD, 1, "FMMC_KEY_TIP8", "", "", "", "", "", 120);
        }

        public static void TestConnection()
        {
            _cachedKey = null;
            string key = LoadApiKey();
            if (string.IsNullOrEmpty(key))
            {
                PoliceData.Notify("~r~[AI Chat]~w~ Missing gemini_key.txt in scripts/");
                return;
            }
            lock (_lock)
            {
                if (_requestInFlight) { PoliceData.Notify("~y~[AI Chat]~w~ Request already running..."); return; }
                _requestInFlight = true;
                _pendingIsTest = true;
            }
            ShowDialogueCard("Radio check...", "Gemini AI", "~b~", "Testing connection...", 8000);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err;
                string reply = CallGeminiWithFallback(key,
                    "Reply with just: ONLINE AND READY [MOOD:CALM] [ACTION:NONE]",
                    "Officer: radio check", out err);
                lock (_lock)
                {
                    _pendingReplyPed = null;
                    _pendingQuestion = "Radio check";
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

            ShowDialogueCard(officerLine, rec.FullName, "~y~", "Thinking...", 10000);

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

            string rOff = null, rSpk = null, rClr = null, rTxt = null, nMsg = null;
            lock (_lock)
            {
                if (_pendingHudTxt != null)
                {
                    rOff = _pendingHudOff;
                    rSpk = _pendingHudSpk;
                    rClr = _pendingHudClr;
                    rTxt = _pendingHudTxt;
                    _pendingHudOff = null;
                    _pendingHudSpk = null;
                    _pendingHudClr = null;
                    _pendingHudTxt = null;
                }
                if (_pendingNotify != null)
                {
                    nMsg = _pendingNotify;
                    _pendingNotify = null;
                }
            }
            if (nMsg != null) PoliceData.Notify(nMsg);
            if (rTxt != null) ShowDialogueCard(rOff ?? "", rSpk ?? "Dispatch", rClr ?? "~b~", rTxt, 7500);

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
                ShowDialogueCard(question ?? "", "AI Error", "~r~", err, 9000);
                PoliceData.Notify("~r~[AI Error]~w~ " + err);
                return;
            }
            if (reply == null) return;

            if (isTest)
            {
                PoliceData.PlayRadioAck();
                ShowDialogueCard("Radio check", "Gemini AI", "~g~", StripTags(reply), 6000);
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

            ShowDialogueCard(question ?? "", rec.FullName, color, clean, 11000);

            if (PedVoiceTtsEnabled)
                EnqueuePedVoice(rec.Gender == "Female", clean);
            else
                PlayMoodVoice(target, mood);

            if (!string.IsNullOrEmpty(question) && IsAskingForId(question) && action != "FLEE" && action != "FIGHT" && mood != "ANGRY")
            {
                VehicleRecord vrec = (target.IsInVehicle() && target.CurrentVehicle != null && target.CurrentVehicle.Exists())
                    ? PoliceData.GetOrCreateVehicleRecord(target.CurrentVehicle, target)
                    : TrafficStopAndALPR.TargetVehicleRec;
                UiRenderer.ShowDocuments(rec, vrec, 10000);
            }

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
                    TrafficStopAndALPR.TargetDriver = target;
                    TrafficStopAndALPR.State = StopState.Pursuit;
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

        private static byte[] CallGeminiTtsWithFallback(string key, string spokenText, string voiceName, bool radioFilter, out string error)
        {
            byte[] res = CallGeminiTts(key, TTS_MODEL_PRIMARY, spokenText, voiceName, radioFilter, out error);
            if (res != null) return res;
            if (error != null && error.Contains("429")) return null;
            string err2;
            byte[] res2 = CallGeminiTts(key, TTS_MODEL_FALLBACK, spokenText, voiceName, radioFilter, out err2);
            if (res2 != null) { error = null; return res2; }
            error = err2 ?? error;
            return null;
        }

        private static byte[] CallGeminiTts(string key, string model, string spokenText, string voiceName, bool radioFilter, out string error)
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
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;

                string body = "{"
                    + "\"contents\":[{\"parts\":[{\"text\":\"" + JsonEscape(spokenText) + "\"}]}],"
                    + "\"generationConfig\":{"
                    + "\"responseModalities\":[\"AUDIO\"],"
                    + "\"speechConfig\":{\"voiceConfig\":{\"prebuiltVoiceConfig\":{\"voiceName\":\"" + voiceName + "\"}}}"
                    + "}}";

                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req.ContentLength = bytes.Length;
                using (Stream rs = req.GetRequestStream())
                    rs.Write(bytes, 0, bytes.Length);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    string b64 = ExtractInlineAudioBase64(json);
                    if (string.IsNullOrEmpty(b64))
                    {
                        error = "No audio returned by TTS model.";
                        return null;
                    }
                    byte[] rawPcm = Convert.FromBase64String(b64);
                    if (rawPcm.Length >= 4 && rawPcm[0] == 'R' && rawPcm[1] == 'I' && rawPcm[2] == 'F' && rawPcm[3] == 'F')
                        return rawPcm;

                    byte[] processed = radioFilter ? ApplyPoliceRadioFilter(rawPcm, 24000) : rawPcm;
                    return BuildWavFromPcm(processed, 24000);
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
                            if (errBody.Length > 100) errBody = errBody.Substring(0, 100);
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

        private static byte[] ApplyPoliceRadioFilter(byte[] pcm, int sampleRate)
        {
            int samples = pcm.Length / 2;
            byte[] outBytes = new byte[pcm.Length];
            double hpPrevIn = 0, hpPrevOut = 0;
            double lpPrev = 0;
            double hpAlpha = 0.92;
            double lpAlpha = 0.55;
            int tailStart = Math.Max(0, samples - (sampleRate * 3) / 100);

            for (int i = 0; i < samples; i++)
            {
                short s = BitConverter.ToInt16(pcm, i * 2);
                double x = s / 32768.0;

                double hp = hpAlpha * (hpPrevOut + x - hpPrevIn);
                hpPrevIn = x;
                hpPrevOut = hp;

                lpPrev += lpAlpha * (hp - lpPrev);

                double y = lpPrev * 1.45;
                if (y > 0.95) y = 0.95;
                else if (y < -0.95) y = -0.95;

                if (i < (sampleRate * 4) / 100)
                    y += Math.Sin(2.0 * Math.PI * 1250.0 * i / sampleRate) * 0.12;
                else if (i >= tailStart)
                    y += Math.Sin(2.0 * Math.PI * 950.0 * i / sampleRate) * 0.08;

                if (y > 0.98) y = 0.98;
                else if (y < -0.98) y = -0.98;

                short os = (short)(y * 32767.0);
                outBytes[i * 2] = (byte)(os & 0xFF);
                outBytes[i * 2 + 1] = (byte)((os >> 8) & 0xFF);
            }
            return outBytes;
        }

        private static byte[] BuildWavFromPcm(byte[] pcm, int sampleRate)
        {
            int byteRate = sampleRate * 2;
            byte[] wav = new byte[44 + pcm.Length];
            using (MemoryStream ms = new MemoryStream(wav))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + pcm.Length);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(byteRate);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(pcm.Length);
                bw.Write(pcm);
            }
            return wav;
        }

        private static string ExtractInlineAudioBase64(string json)
        {
            int inlineIdx = json.IndexOf("\"inlineData\"");
            if (inlineIdx < 0) return null;
            int dataIdx = json.IndexOf("\"data\"", inlineIdx);
            if (dataIdx < 0) return null;
            int colon = json.IndexOf(':', dataIdx + 6);
            if (colon < 0) return null;
            int qStart = json.IndexOf('\"', colon + 1);
            if (qStart < 0) return null;
            int qEnd = json.IndexOf('\"', qStart + 1);
            if (qEnd < 0) return null;
            return json.Substring(qStart + 1, qEnd - qStart - 1).Replace("\\n", "").Replace("\r", "").Replace("\n", "").Trim();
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
                            if (errBody.Length > 100) errBody = errBody.Substring(0, 100);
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
            NativeMenu menu = new NativeMenu("AI RP Chat", "Live Gemini Dialogue & Mic Test");
            pool.Add(menu);

            NativeItem testMicBtn = new NativeItem("~g~Test iPad Mic (waveIn 3s)", "Tests if BlackPort records your mic.");
            testMicBtn.Activated += (s, e) => { menu.Visible = false; TestMicWaveIn(); };
            menu.Add(testMicBtn);

            NativeCheckboxItem pedVoiceToggle = new NativeCheckboxItem("AI Ped Voice (Uses TTS Quota)", "Speaks ped replies (~10/day free limit).", PedVoiceTtsEnabled);
            pedVoiceToggle.CheckboxChanged += (s, e) => PedVoiceTtsEnabled = pedVoiceToggle.Checked;
            menu.Add(pedVoiceToggle);

            NativeCheckboxItem radioToggle = new NativeCheckboxItem("Radio Voice (Officer/Dispatch)", "AI voice radio for duty, backup & calls.", RadioVoiceEnabled);
            radioToggle.CheckboxChanged += (s, e) => RadioVoiceEnabled = radioToggle.Checked;
            menu.Add(radioToggle);

            NativeItem preCacheBtn = new NativeItem("~b~Pre-Cache 6 Core Radio Clips", "Takes ~2 min quietly (respects 3/min limit).");
            preCacheBtn.Activated += (s, e) => PreCacheRadioVoices();
            menu.Add(preCacheBtn);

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

            NativeItem suspectShortcut = new NativeItem("~y~> Cuff / Search / Arrest", "Open Suspect & Evidence actions.");
            suspectShortcut.Activated += (s, e) => { menu.Visible = false; if (OpenSuspectMenuAction != null) OpenSuspectMenuAction(); };
            menu.Add(suspectShortcut);

            NativeItem stopShortcut = new NativeItem("~b~> Traffic Stop Actions", "DUI test, Felony Stop, Search, Clear.");
            stopShortcut.Activated += (s, e) => { menu.Visible = false; if (OpenStopMenuAction != null) OpenStopMenuAction(); };
            menu.Add(stopShortcut);

            NativeItem testVoice = new NativeItem("Test Radio Voice (10-41)", "Plays 2-way Officer + Dispatch radio.");
            testVoice.Activated += (s, e) => { menu.Visible = false; TestRadioVoice(); };
            menu.Add(testVoice);

            NativeItem testBtn = new NativeItem("Test AI Connection", "Verifies BlackPort HTTPS & API key.");
            testBtn.Activated += (s, e) => TestConnection();
            menu.Add(testBtn);

            NativeItem clearMem = new NativeItem("Reset Conversation", "Switch ped / clear AI memory.");
            clearMem.Activated += (s, e) =>
            {
                _history.Clear();
                _lastSpokenPed = null;
                _cardHideAtMs = 0;
                PoliceData.Notify("~y~[AI Chat]~w~ Cleared conversation memory.");
            };
            menu.Add(clearMem);

            return menu;
        }
    }
}
