using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Input = UnityEngine.Input;

namespace NOReplay
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("NuclearOption.exe")]
    public partial class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "you.noreplay";
        public const string PluginName = "NO Replay";
        public const string PluginVersion = "0.1.1";

        /// <summary>Hearing range for missile motor and flight audio. Farther than this, a Play() is dropped.</summary>
        internal const float OrdMaxAudioDist = 900f;

        internal static ReplayLog Log = new ReplayLog();
        internal static Harmony Harmony = null!;
        internal static ReplayDocument? CurrentDoc;
        static bool _staticHandlerStarted;
        internal static ReplayClock Clock = new ReplayClock();

        float _logAcc;
        List<string> _replayFiles = new List<string>();
        int _replayIndex;
        bool _pickerOpen;
        bool _replayLive;
        bool _seenWorld;
        bool _pendingOfficialStart;
        bool _tlShow;
        bool _tlMap;
        internal static bool TrailsOn;
        internal static bool ShowKillFeed = true;
        internal static bool ShowChat = true;
        internal static bool ShowSystem = true;
        internal static bool PatternOn;
        internal static bool PerfLog;
        internal static float TrailSeconds = 60f;
        static bool _holdClock;
        static bool _openingGate;
        static bool _playAfterOpen;
        static float _openingArm = -1f;
        static int _staticExpect = -1;
        static bool _seekHold;
        static bool _seekResume;
        static float _seekHoldUntil;
        internal static bool SpawnRush;
        Vector2 _pickerScroll;
        internal static ConfigEntry<string>? ReplayFolder;
        string _folderEdit = "";

        static string DllDir()
        {
            try
            {
                string loc = typeof(Plugin).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    string? d = Path.GetDirectoryName(loc);
                    if (!string.IsNullOrEmpty(d)) return d;
                }
            }
            catch { }
            try { return Paths.PluginPath; }
            catch { return "."; }
        }

        static string FolderSavePath() => Path.Combine(DllDir(), "replay_folder.txt");

        static string DefaultReplayFolder()
        {
            try
            {
                string root = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(root))
                    return Path.Combine(root, "Replays");
            }
            catch { }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low",
                "Shockfront", "NuclearOption", "Replays");
        }

        static bool SameFolder(string? a, string? b)
        {
            return string.Equals(NormalizeFolder(a), NormalizeFolder(b), StringComparison.OrdinalIgnoreCase);
        }

        static string NormalizeFolder(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string folder = path.Trim().TrimEnd('/', '\\');
            try { folder = Path.GetFullPath(folder); }
            catch { }
            return folder;
        }

        internal static string ReplayDirectory()
        {
            string folder = ReplayFolder != null ? ReplayFolder.Value : "";
            folder = (folder ?? "").Trim();
            if (folder.Length == 0) folder = DefaultReplayFolder();
            return folder;
        }

        void OnReplayFolderChanged(object sender, EventArgs e)
        {
            string folder = ReplayFolder != null ? (ReplayFolder.Value ?? "").Trim() : "";
            _folderEdit = folder;
            SaveFolderBesideDll(folder);
        }

        static string? ReadConfigRaw(ConfigFile config, string section, string key)
        {
            try
            {
                string path = config.ConfigFilePath;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string? current = null;
                foreach (var line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (t.Length >= 2 && t[0] == '[' && t[t.Length - 1] == ']')
                    {
                        current = t.Substring(1, t.Length - 2).Trim();
                        continue;
                    }
                    if (!string.Equals(current, section, StringComparison.Ordinal)) continue;
                    if (t.Length == 0 || t[0] == '#' || t[0] == ';') continue;
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    if (!string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.Ordinal)) continue;
                    string value = t.Substring(eq + 1).Trim();
                    if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                        value = value.Substring(1, value.Length - 2);
                    return value;
                }
            }
            catch { }
            return null;
        }

        static void SaveFolderBesideDll(string folder)
        {
            try { File.WriteAllText(FolderSavePath(), folder ?? ""); }
            catch { }
        }

        static string LoadFolderBesideDll(string fallback)
        {
            try
            {
                string p = FolderSavePath();
                if (File.Exists(p))
                {
                    string t = File.ReadAllText(p).Trim();
                    if (t.Length > 0) return t;
                }
            }
            catch { }
            return fallback;
        }

        internal static GameObject? _ghost;
        static readonly List<GameObject> _ghosts = new List<GameObject>();
        static readonly List<ReplayGhost> _ghostComps = new List<ReplayGhost>();
        internal static List<ReplayGhost> GhostComps => _ghostComps;

        internal static int ActiveGhostCount()
        {
            int n = 0;
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var g = _ghostComps[i];
                if (g != null && g.gameObject.activeSelf) n++;
            }
            return n;
        }

        static void AddGhost(GameObject go)
        {
            _ghosts.Add(go);
            _ghostComps.Add(go != null ? go.GetComponent<ReplayGhost>() : null);
        }
        static readonly List<ReplayObject> _pendingAir = new List<ReplayObject>();
        static readonly Dictionary<string, UnityEngine.Object?> _defCache = new Dictionary<string, UnityEngine.Object?>();
        static int _followIndex = -1;
        static bool _follow;

        private void Awake()
        {
            try { Logger.LogInfo("NOReplay Awake"); } catch { }
            try { Log.Open(Path.Combine(DllDir(), "NOReplay.log")); } catch { }
            Log.LogInfo("BUILD 0.1.1 Awake");
            try
            {
                string def = DefaultReplayFolder();
                string? previousPicker = ReadConfigRaw(Config, "Paths", "ReplayFolder");
                string? previousOutput = ReadConfigRaw(Config, "General Settings", "OutputPath");
                string initial = def;
                bool pickerSet = !string.IsNullOrWhiteSpace(previousPicker);
                bool outputSet = !string.IsNullOrWhiteSpace(previousOutput);
                if (pickerSet && outputSet && !SameFolder(previousPicker, previousOutput))
                {
                    // The picker path wins, unless it is still the built-in folder and the old save path is not.
                    if (SameFolder(previousPicker, def) && !SameFolder(previousOutput, def))
                        initial = previousOutput!.Trim();
                    else
                        initial = previousPicker!.Trim();
                }
                else if (pickerSet)
                    initial = previousPicker!.Trim();
                else if (outputSet)
                    initial = previousOutput!.Trim();
                ReplayFolder = Config.Bind(
                    "General Settings",
                    "Replay Folder",
                    initial,
                    "Folder for saving new recordings and loading replays. The same path is kept in replay_folder.txt next to the plugin. Default: the game's persistent data folder plus Replays.");
                ReplayFolder.SettingChanged += OnReplayFolderChanged;
                string saved = LoadFolderBesideDll("");
                if (!string.IsNullOrWhiteSpace(saved) && saved.Trim() != (ReplayFolder.Value ?? "").Trim())
                    ReplayFolder.Value = saved.Trim();
                else
                    _folderEdit = (ReplayFolder.Value ?? "").Trim();
                try
                {
                    PerfLog = Config.Bind(
                        "Debug",
                        "PerfLog",
                        false,
                        "During a replay, write the average update time every 5 seconds, a line when a frame takes longer than 30 ms, and counts of created and destroyed objects. Off by default.").Value;
                }
                catch { }
                Harmony = new Harmony(PluginGuid);
                try { InstallListenPatches(); }
                catch (Exception ex) { Log.LogError("Listen-Patches: " + ex); }
                try { Harmony.PatchAll(typeof(CameraTVPatch).Assembly); }
                catch (Exception ex) { Log.LogError("TV-Patch: " + ex); }
                try { Record.Init(Config); }
                catch (Exception ex) { Log.LogError("Record.Init: " + ex); }
                try
                {
                    var mm = FindGameType("MissionManager");
                    if (mm != null)
                        InstallMissionStartGuard(mm, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    InstallSpawnGuard();
                }
                catch (Exception ex) { Log.LogError("StartMission guard: " + ex); }
                Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
                SceneManager.sceneUnloaded += OnSceneUnloaded;
            }
            catch (Exception ex)
            {
                Log.LogError("Awake: " + ex);
                try { Logger.LogError("NOReplay Awake: " + ex); } catch { }
            }
        }

        private void OnDestroy()
        {
            ClearReplaySelection(false);
            RestoreReplayKeys();
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            Harmony?.UnpatchSelf();
            Log.Close();
        }

        void OnSceneUnloaded(Scene scene)
        {
            if (!string.Equals(scene.name, "GameWorld", StringComparison.OrdinalIgnoreCase)) return;
            Record.Stop("left mission");
            if (CurrentDoc == null && !_replayLive) return;
            EndReplay("GameWorld entladen");
        }

        void EndReplay(string why)
        {
            ClearReplaySelection(false);
            RestoreReplayKeys();
            _replayLive = false;
            _seenWorld = false;
            if (_tlShow || _tlMap)
            {
                bool map = false;
                try { map = DynamicMap.mapMaximized; } catch { }
                _tlShow = false;
                _tlMap = false;
                Log.LogInfo("Timeline visible=false map=" + (map ? "true" : "false"));
            }
            _ordnanceWarmed = false;
            _warmLeft.Clear();
            _warmSeen.Clear();
            _aircraftQueued = false;
            _holdClock = false;
            _openingGate = false;
            _playAfterOpen = false;
            _openingArm = -1f;
            _staticExpect = -1;
            _openingSkipped.Clear();
            _hurryAt = 0f;
            _seekHold = false;
            _seekResume = false;
            SpawnRush = false;
            _pickerOpen = false;
            ReplayRounds.Clear();
            BoomAudio.Clear();
            CurrentDoc = null;
            for (int i = 0; i < _ghostComps.Count; i++)
                _ghostComps[i]?.ReleaseScorches("end");
            ReplayGhost.ReleaseOwnedScorches("end");
            FeedPlayback.Reset();
            ClearSpentOrdnance();
            ClearWarm();
            ReplayPerf.ResetLife();
            _staticHandlerStarted = false;
            ResetMissionCatchup();
            Clock.Reset(0f);
            _menuHooked = false;
            _replayBtn = null;
            StateTextId = 0;
            Log.LogInfo("Replay ended, timeline off. " + why);
        }

        private void Update()
        {
            TickWorldStart();
            TickBindGhosts();
            if (CurrentDoc != null)
            {
                long perfStamp = ReplayPerf.Stamp();
                ReplayPerf.EndJump();
                StepParticleReset();
                float jumpFrom = Clock.Time;
                int jumpSerial = Clock.SeekSerial;
                if (HotkeyDown(RecordConfig.PlayPauseKey, KeyCode.Space))
                {
                    if (_openingGate) _playAfterOpen = true;
                    else
                    {
                        _holdClock = false;
                        Clock.Paused = !Clock.Paused;
                    }
                }
                if (HotkeyDown(RecordConfig.Speed1Key, KeyCode.Alpha1)) Clock.Speed = 1f;
                if (HotkeyDown(RecordConfig.Speed2Key, KeyCode.Alpha2)) Clock.Speed = 2f;
                if (HotkeyDown(RecordConfig.Speed4Key, KeyCode.Alpha4)) Clock.Speed = 4f;
                if (!_openingGate && HotkeyDown(RecordConfig.SeekBackKey, KeyCode.LeftArrow)) Clock.Seek(Clock.Time - 5f);
                if (!_openingGate && HotkeyDown(RecordConfig.SeekForwardKey, KeyCode.RightArrow)) Clock.Seek(Clock.Time + 5f);
                EnsureReplayKeysMuted();
                if (!ReplayTextFocused())
                {
                    if (HotkeyDown(RecordConfig.ToggleTrailsKey, KeyCode.T)) ToggleTrails();
                    if (HotkeyDown(RecordConfig.LookAtLockKey, KeyCode.F)) ToggleLookLock();
                    if (HotkeyDown(RecordConfig.CasePatternKey, KeyCode.P)) TogglePattern();
                }
                if (Clock.SeekSerial != jumpSerial && !_openingGate && Clock.Time > jumpFrom + 2f)
                {
                    _seekHold = true;
                    _seekResume = !Clock.Paused;
                    _seekHoldUntil = Time.unscaledTime + 2f;
                }
                if (_seekHold)
                    Clock.Paused = true;
                if (_holdClock)
                {
                    Clock.Paused = true;
                    if (Clock.Time > 0.001f) Clock.Seek(0f);
                }
                Clock.Tick(Time.unscaledDeltaTime);
                ReplayGhost.SyncOwnedScorches(Clock.Time, Clock.Speed < -0.01f ? "reverse" : "seek");
                bool wentBack = Clock.WentBack;
                if (Clock.WentBack)
                {
                    Clock.WentBack = false;
                    ResetParticles();
                }
                if (Clock.SeekSerial != jumpSerial)
                    ReplayPerf.BeginJump("seek", jumpFrom, Clock.Time);
                else if (wentBack)
                    ReplayPerf.BeginJump("reverse", jumpFrom, Clock.Time);
                if (Clock.SeekSerial != _lockSerial)
                {
                    _lockSerial = Clock.SeekSerial;
                    for (int i = 0; i < _ghostComps.Count; i++)
                        _ghostComps[i]?.ApplyLock();
                }
                long section = ReplayPerf.Stamp();
                // Time is frozen and the queue has nothing to show. A seek
                // changes the serial above, so that frame still spawns and redraws.
                bool freezeIdle = Clock.Paused
                    && Clock.SeekSerial == jumpSerial
                    && !_openingGate
                    && !_holdClock
                    && !_seekHold
                    && DuePending(Clock.Time) == 0;
                if (!freezeIdle)
                    TickGhostSpawns();
                KeepReplayCamera();
                TickGhostSleep();
                ApplyOrdnanceSeeks();
                ReplayPerf.Add("spawn", ReplayPerf.Stamp() - section);
                if (InGameWorld() && Time.timeSinceLevelLoad > 2f)
                {
                    // OnStartServer calls StartMission only after the map settings exist.
                    // Keep trying until that start returns. One early call throws and
                    // cancels the game's wait, so the catch-up uses the same gate.
                    EnsureReplayMissionStarted();
                    if (!_staticHandlerStarted)
                    {
                        _staticHandlerStarted = true;
                        ReplayStaticHandler.StartFor(CurrentDoc);
                    }
                }
                section = ReplayPerf.Stamp();
                TickMissileBooms();
                BoomAudio.Tick(Clock.Time, Clock.Paused, Clock.Speed, Clock.SeekSerial);
                TickReplaySelection();
                ReplayPerf.Add("booms", ReplayPerf.Stamp() - section);
                section = ReplayPerf.Stamp();
                if (!freezeIdle)
                    TickTrails();
                ReplayPerf.Add("trails", ReplayPerf.Stamp() - section);
                if (!freezeIdle)
                    WarmOrdnance();
                FlushDeferredKit();
                section = ReplayPerf.Stamp();
                if (!freezeIdle)
                    ShellReplay.Tick(CurrentDoc, Clock.Time);
                ReplayRounds.Tick(Clock.Time, Clock.Paused);
                ReplayPerf.Add("shells", ReplayPerf.Stamp() - section);
                section = ReplayPerf.Stamp();
                FeedPlayback.Tick(CurrentDoc, Clock.Time, Clock.Paused);
                ReplayPerf.Add("feed", ReplayPerf.Stamp() - section);
                TickOpeningLoad();
                TickSeekHold();
                TickPanel();
                ReplayPerf.Add("plugin", ReplayPerf.Stamp() - perfStamp);
            }
            TickMenuButton();
            TickLeaveReplay();
            TickOfficialStart();
            if (HotkeyDown(RecordConfig.StartStopRecordingKey, KeyCode.F8))
            {
                Log.LogInfo("Record key pressed.");
                Record.Toggle();
            }
        }

        void LateUpdate()
        {
            if (!PerfLog || CurrentDoc == null) return;
            ReplayPerf.EndFrame(Clock.Time, Time.unscaledDeltaTime);
        }

        internal static void ToggleTrails()
        {
            TrailsOn = !TrailsOn;
        }

        internal static void TogglePattern()
        {
            PatternOn = !PatternOn;
        }

        static FieldInfo? _insideInput;
        static Func<bool>? _insideInputGet;
        static bool _insideInputLooked;

        // IsDown() is the configured key and its modifiers, but it stays quiet
        // while any other key is held. The old GetKeyDown checks did not, so a
        // trail toggle still works during WASD. A missing entry keeps the old key.
        internal static bool HotkeyDown(ConfigEntry<KeyboardShortcut>? entry, KeyCode fallback)
        {
            if (entry == null) return Input.GetKeyDown(fallback);
            try
            {
                KeyboardShortcut key = entry.Value;
                if (key.IsDown()) return true;
                if (key.MainKey == KeyCode.None) return false;
                if (!Input.GetKeyDown(key.MainKey)) return false;
                foreach (KeyCode mod in key.Modifiers)
                {
                    if (mod == KeyCode.None) continue;
                    if (!Input.GetKey(mod)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        internal static bool ReplayTextFocused()
        {
            if (GUIUtility.keyboardControl != 0) return true;
            if (!_insideInputLooked)
            {
                _insideInputLooked = true;
                var checker = FindGameType("InputFieldChecker");
                _insideInput = checker?.GetField("InsideInputField", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (_insideInput != null) _insideInputGet = FieldFast.StaticBoolGetter(_insideInput);
            }
            try
            {
                if (_insideInputGet != null) return _insideInputGet();
                return _insideInput?.GetValue(null) is bool on && on;
            }
            catch { return false; }
        }

        float _panelAt;

        int _ordSeekSerial;
        int _lockSerial = -1;

        static readonly List<ReplayGhost> _ordRespawn = new List<ReplayGhost>();
        static readonly List<ReplayGhost> _ordRetire = new List<ReplayGhost>();
        static readonly List<ReplayObject> _spentOrd = new List<ReplayObject>();

        internal static void QueueOrdnanceRespawn(ReplayGhost rg)
        {
            if (rg != null && !_ordRespawn.Contains(rg))
                _ordRespawn.Add(rg);
        }

        static void FlushOrdnanceRespawn()
        {
            if (_ordRespawn.Count == 0) return;
            int budget = 1;
            for (int i = 0; i < _ordRespawn.Count && budget > 0;)
            {
                var rg = _ordRespawn[i];
                _ordRespawn.RemoveAt(i);
                budget--;
                if (rg == null) continue;
                var track = rg.Track;
                var go = rg.gameObject;
                ReleaseCameraIfOn(go);
                _ghosts.Remove(go);
                _ghostComps.Remove(rg);
                if (track != null && !_pendingAir.Contains(track))
                    _pendingAir.Add(track);
                if (go != null)
                    UnityEngine.Object.Destroy(go);
            }
        }

        internal static void QueueOrdnanceRetire(ReplayGhost rg)
        {
            if (rg != null && !_ordRetire.Contains(rg))
                _ordRetire.Add(rg);
        }

        static void FlushRetiredOrdnance()
        {
            if (_ordRetire.Count == 0) return;
            var rg = _ordRetire[0];
            _ordRetire.RemoveAt(0);
            if (rg == null) return;
            if (rg.IsTrackAlive()) return;
            var track = rg.Track;
            var go = rg.gameObject;
            if (go != null)
            {
                _ghosts.Remove(go);
                _ghostComps.Remove(rg);
            }
            if (track != null && !_spentOrd.Contains(track))
                _spentOrd.Add(track);
            if (go != null)
                UnityEngine.Object.Destroy(go);
        }

        internal static void ClearSpentOrdnance()
        {
            _ordRetire.Clear();
            _spentOrd.Clear();
            ReplayGhost.ClearLooseWrecks();
            ClearPooledHolds();
        }

        void ApplyOrdnanceSeeks()
        {
            if (Clock.SeekSerial != _ordSeekSerial)
            {
                _ordSeekSerial = Clock.SeekSerial;
                float t = Clock.Time;
                for (int i = 0; i < _ghostComps.Count; i++)
                {
                    var rg = _ghostComps[i];
                    if (rg == null || !rg.IsOrdnancePublic) continue;
                    rg.OnReplaySeek(t);
                }
            }
            FlushOrdnanceRespawn();
            FlushRetiredOrdnance();
            ReplayGhost.TickLooseWrecks();
            TickPooledEffects();
        }

        void TickMissileBooms()
        {
            float t = Clock.Time;
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var rg = _ghostComps[i];
                if (rg == null || !rg.IsOrdnancePublic) continue;
                rg.TryBoom(t);
            }
        }

        static void ClearAllTrails()
        {
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var rg = _ghostComps[i];
                if (rg == null) continue;
                rg.ForceHideTrail();
            }
        }

        void TickTrails()
        {
            float t = Clock.Time;
            float len = TrailsOn ? TrailSeconds : 0f;
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var rg = _ghostComps[i];
                if (rg == null) continue;
                rg.UpdateTrail(t, len);
            }
        }

        void TickPanel()
        {
            if (Time.unscaledTime - _panelAt < 0.4f) return;
            _panelAt = Time.unscaledTime;
            var camType = FindGameType("CameraStateManager");
            if (camType == null) return;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var fFollow = camType.GetField("followingUnit", flags);
            if (fFollow == null) return;
            foreach (var cam in Resources.FindObjectsOfTypeAll(camType))
            {
                var unit = fFollow.GetValue(cam) as Component;
                if (unit == null) continue;
                var go = unit.gameObject;
                var ghost = go.GetComponent<ReplayGhost>() ?? go.GetComponentInParent<ReplayGhost>();
                if (ghost == null) continue;
                string? player = ghost.Track?.Pilot;
                if (string.IsNullOrEmpty(player)) player = PlayerNameFromCallSign(ghost.Track?.CallSign);
                ApplyPanel(ghost.gameObject, ghost.Track, string.IsNullOrEmpty(player) ? ghost.Track?.Name : player);
                break;
            }
        }

        static int _particleSweep = -1;

        static void ResetParticles()
        {
            _particleSweep = 0;
            StepParticleReset();
        }

        static void StepParticleReset()
        {
            if (_particleSweep < 0) return;
            int budget = 24;
            while (budget > 0 && _particleSweep < _ghostComps.Count)
            {
                var rg = _ghostComps[_particleSweep];
                _particleSweep++;
                budget--;
                rg?.ClearRewindParticles();
            }
            if (_particleSweep >= _ghostComps.Count) _particleSweep = -1;
        }

        static void TickGhostSleep()
        {
            // Only check a quarter of the ghosts each frame.
            if (_ghostComps.Count == 0) return;
            int stride = 4;
            int start = Time.frameCount % stride;
            for (int i = start; i < _ghostComps.Count; i += stride)
            {
                var rg = _ghostComps[i];
                if (rg == null) continue;
                rg.ApplyLock();
                var go = rg.gameObject;
                if (go == null) continue;
                bool on = rg.KeepsGhostActive();
                if (go.activeSelf == on) continue;
                if (!on)
                {
                    rg.OrphanLiveRounds();
                    rg.ForceWreck();
                    rg.NoteOrdnanceAsleep();
                    ReleaseCameraIfOn(go);
                    if (rg.IsOrdnancePublic && !rg.IsFlare)
                        QueueOrdnanceRetire(rg);
                }
                go.SetActive(on);
                if (!on) SetMapIcon(go, false);
            }
        }

        static bool InGameWorld()
        {
            var scene = SceneManager.GetActiveScene();
            return string.Equals(scene.name, "GameWorld", StringComparison.OrdinalIgnoreCase)
                || (scene.path ?? "").IndexOf("GameWorld", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        string _sceneLogged = "";

        static bool MainMenuVisible()
        {
            var scene = SceneManager.GetActiveScene();
            string n = scene.name ?? "";
            string p = scene.path ?? "";
            return string.Equals(n, "MainMenu", StringComparison.OrdinalIgnoreCase)
                || p.EndsWith("MainMenu/MainMenu.unity", StringComparison.OrdinalIgnoreCase);
        }

        void TickLeaveReplay()
        {
            var scene = SceneManager.GetActiveScene();
            string id = (scene.name ?? "") + "|" + (scene.path ?? "");
            if (id != _sceneLogged)
            {
                _sceneLogged = id;
                ClearHqCache();
                Log.LogInfo("Scene changed: name=" + scene.name + " path=" + scene.path);
            }
            if (!InGameWorld())
            {
                _datum = null;
                _datumLogged = false;
                if (_pendingOfficialStart) return;
                if (!_seenWorld) return;
                if (!MainMenuVisible()) return;
                if (CurrentDoc == null && !_replayLive) return;
                EndReplay("Szene=" + scene.name);
                return;
            }
            if (_replayLive || CurrentDoc != null) _seenWorld = true;
            EnsureDatum();
        }

        void ScanReplays()
        {
            string folder = ReplayDirectory();
            _replayFiles.Clear();
            if (Directory.Exists(folder))
            {
                _replayFiles.AddRange(Directory.GetFiles(folder, "*.acmi"));
                _replayFiles.AddRange(Directory.GetFiles(folder, "*.zip.acmi"));
            }
            var unique = new List<string>();
            foreach (var f in _replayFiles)
                if (!unique.Contains(f)) unique.Add(f);
            _replayFiles = unique;
            _replayFiles.Sort();
            Log.LogInfo($"Replay files found: {_replayFiles.Count} in {folder}");
            for (int i = 0; i < _replayFiles.Count; i++)
                Log.LogInfo($"  [{i}] {_replayFiles[i]}");
        }

        static void ApplyWeather(ReplayDocument doc)
        {
            if (doc.TimeOfDay < 0f) return;
            try
            {
                var li = UnityEngine.Object.FindObjectOfType<LevelInfo>();
                if (li == null) return;
                li.SetTimeOfDay(doc.TimeOfDay);
                if (doc.Conditions >= 0f) li.conditions = doc.Conditions;
                if (doc.CloudHeight >= 0f) li.cloudHeight = doc.CloudHeight;
                if (doc.WindSpeed >= 0f) li.windSpeed = doc.WindSpeed;
                if (doc.WindTurbulence >= 0f) li.windTurbulence = doc.WindTurbulence;
                if (doc.MoonPhase >= 0f) li.moonPhase = doc.MoonPhase;
                Log.LogInfo("Weather: TOD=" + doc.TimeOfDay.ToString("0.0") + " cond=" + doc.Conditions.ToString("0.0") + " cloud=" + doc.CloudHeight.ToString("0"));
            }
            catch (Exception ex) { Log.LogError("Weather: " + ex); }
        }

        void LoadReplayAt(int index)
        {
            // A live mission's StartMission sets the finished flag. Leaving that
            // world for a replay does not, so the replay start was skipped.
            ResetMissionCatchup();
            if (_replayFiles.Count == 0) return;
            if (index < 0) index = 0;
            if (index >= _replayFiles.Count) index = _replayFiles.Count - 1;
            _replayIndex = index;
            string path = _replayFiles[index];
            try
            {
                var doc = AcmiParser.Load(path);
                ClearWarm();
                CurrentDoc = doc;
                ResetMapIconLog();
                BoomAudio.Clear();
                _replayCam = null;
                _camFreed = false;
                Clock.Reset(doc.Duration);
                Clock.Seek(0f);
                Clock.Paused = true;
                _holdClock = true;
                _openingGate = true;
                _playAfterOpen = false;
                _openingArm = -1f;
                _staticExpect = -1;
                _openingSkipped.Clear();
                _hurryAt = 0f;
                _seekHold = false;
                _seekResume = false;
                SpawnRush = false;
                Log.LogInfo($"Loaded [{index + 1}/{_replayFiles.Count}]: {Path.GetFileName(path)}");
                Log.LogInfo("Debris playback debris-2");
                int players = 0;
                foreach (var o in doc.Objects)
                    if (!string.IsNullOrEmpty(PlayerNameFromCallSign(o.CallSign))) players++;
                Log.LogInfo($"Title={doc.Title}  MapId={doc.MapId}  Dauer={doc.Duration:0.0}s  Objekte={doc.Objects.Count}  Spieler={players}");
                float minBorn = 9999f;
                int withPose = 0;
                foreach (var o in doc.Objects)
                {
                    if (o.Samples.Count == 0) continue;
                    withPose++;
                    float b = o.SpawnAt >= 0f ? o.SpawnAt : o.Samples[0].Time;
                    if (b < minBorn) minBorn = b;
                }
                Log.LogInfo("ACMI SpawnAt min=" + minBorn.ToString("0.000") + " withPose=" + withPose);
                int withKit = 0;
                foreach (var o in doc.Objects)
                    if (!string.IsNullOrEmpty(o.Loadout) || !string.IsNullOrEmpty(o.Livery)) withKit++;
                Log.LogInfo("ACMI loadout/livery on " + withKit + " units.");
            }
            catch (Exception ex)
            {
                Log.LogError("Parse fehlgeschlagen: " + ex);
            }
        }

        GUIStyle? _loadStyle;

        // DynamicMap.Maximize sets mapMaximized and raises onMapMaximized.
        // Minimize clears it and raises onMapMinimized. The flag is static,
        // so the timeline can follow the map without searching for the object.
        bool ReplayTimelineOpen()
        {
            if (!_replayLive || CurrentDoc == null || !InGameWorld()) return false;
            bool map = DynamicMap.mapMaximized;
            if (map != _tlShow)
            {
                _tlShow = map;
                _tlMap = map;
                Log.LogInfo("Timeline visible=" + (map ? "true" : "false") + " map=" + (map ? "true" : "false"));
            }
            return map;
        }

        private void OnGUI()
        {
            if (_pickerOpen) DrawReplayPicker();
            else if (ReplayTimelineOpen()) DrawTimeline();
            DrawLoadProgress();
        }

        void DrawLoadProgress()
        {
            if (CurrentDoc == null || !InGameWorld()) return;
            int percent = LoadPercent(Clock.Time);
            if (percent >= 100) return;
            if (_loadStyle == null)
            {
                _loadStyle = new GUIStyle(GUI.skin.label) { fontSize = 22 };
                _loadStyle.normal.textColor = Color.green;
            }
            GUI.Label(new Rect(16f, Screen.height - 42f, 520f, 28f),
                "Loading replay objects: " + percent + "%", _loadStyle);
        }
    }

    internal sealed class ReplayLog
    {
        StreamWriter? _w;
        float _nextFlush;
        public void Open(string path)
        {
            try { _w?.Flush(); } catch { }
            try { _w?.Dispose(); } catch { }
            _w = new StreamWriter(path, false) { AutoFlush = false };
            _nextFlush = Time.unscaledTime + 3f;
        }
        public void Close()
        {
            try { _w?.Flush(); } catch { }
            try { _w?.Dispose(); } catch { }
            _w = null;
        }
        public void LogInfo(object d) => Write("Info", d);
        public void LogDebug(object d)
        {
            if (!RecordConfig.EnableLogging) return;
#pragma warning disable CS0162 // EnableLogging is a constant false. The write stays for a local flip.
            Write("Info", d);
#pragma warning restore CS0162
        }
        public void LogWarning(object d) => Write("Warning", d);
        public void LogError(object d) => Write("Error", d);
        void Write(string lvl, object d)
        {
            try
            {
                if (_w == null) return;
                _w.WriteLine("[" + lvl + "] " + d);
                if (Time.unscaledTime >= _nextFlush)
                {
                    _w.Flush();
                    _nextFlush = Time.unscaledTime + 3f;
                }
            }
            catch { }
        }
    }
}