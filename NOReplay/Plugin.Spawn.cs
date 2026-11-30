using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NOReplay
{
    public partial class Plugin
    {
        static bool _spawnLogged;
        static int _launchSig;
        static bool _camStayLogged;
        static bool _gameSpawnDead;
        static readonly List<ReplayObject> _flareEvents = new List<ReplayObject>();
        static readonly HashSet<ReplayObject> _flareDone = new HashSet<ReplayObject>();
        static float _flareClock = -1f;

        static void CycleFollow(int delta)
        {
            if (_ghosts.Count == 0) return;
            _followIndex = (_followIndex + delta + _ghosts.Count) % _ghosts.Count;
            _ghost = _ghosts[_followIndex];
            _follow = true;
            Log.LogInfo("Follow " + _ghost.name);
            try { TryFollowGhost(_ghost); }
            catch (Exception ex) { Log.LogWarning("Follow: " + (ex.InnerException?.Message ?? ex.Message)); }
        }

        static bool _ordnanceWarmed;
        static readonly System.Collections.Generic.Dictionary<int, System.Collections.Generic.Queue<GameObject>> _pool
            = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.Queue<GameObject>>();

        static readonly HashSet<int> _ordnancePrepared = new HashSet<int>();

        static readonly List<(GameObject prefab, int left)> _warmLeft = new List<(GameObject, int)>();

        static readonly Dictionary<int, int> _poolOwner = new Dictionary<int, int>();

        static readonly List<GameObject> _warmQueue = new List<GameObject>();
        static readonly Dictionary<int, GameObject> _warmReady = new Dictionary<int, GameObject>();
        static readonly HashSet<int> _modelSeen = new HashSet<int>();
        static GameObject? _warming;
        static bool _warmCollected;
        static int _warmTypes;
        static double _warmMs;

        static GameObject? TakePooled(GameObject? prefab, Vector3 pos, Quaternion rot)
        {
            if (prefab == null) return null;
            if (!_pool.TryGetValue(prefab.GetInstanceID(), out var q)) return null;
            while (q.Count > 0)
            {
                var go = q.Dequeue();
                if (go == null) continue;
                StripCameras(go);
                go.transform.SetPositionAndRotation(pos, rot);
                go.SetActive(true);
                StripCameras(go);
                ReleaseCameraIfOn(go);
                _poolOwner[go.GetInstanceID()] = prefab.GetInstanceID();
                return go;
            }
            return null;
        }

        internal static void ReturnOrdnance(GameObject go)
        {
            if (go == null) return;
            StripCameras(go);
            ReleaseCameraIfOn(go);
            go.SetActive(false);
            if (!_poolOwner.TryGetValue(go.GetInstanceID(), out var prefabId)) return;
            if (!_pool.TryGetValue(prefabId, out var q)) return;
            q.Enqueue(go);
        }

        struct HeldEffect
        {
            public GameObject Go;
            public float Until;
            public int Token;
        }

        static readonly List<HeldEffect> _heldEffects = new List<HeldEffect>();
        static readonly Dictionary<int, int> _effectToken = new Dictionary<int, int>();
        static int _nextEffectToken = 1;

        internal static GameObject? RentEffect(GameObject? prefab, Vector3 pos, Quaternion rot, LifeKind kind)
        {
            if (prefab == null) return null;
            int id = prefab.GetInstanceID();
            if (!_pool.ContainsKey(id))
                _pool[id] = new Queue<GameObject>();
            var go = TakePooled(prefab, pos, rot);
            bool created = false;
            if (go == null)
            {
                go = UnityEngine.Object.Instantiate(prefab, pos, rot);
                _poolOwner[go.GetInstanceID()] = id;
                created = true;
            }
            _effectToken[go.GetInstanceID()] = _nextEffectToken++;
            if (created) ReplayPerf.Born(kind);
            return go;
        }

        internal static void ReleaseEffect(GameObject? go)
        {
            if (go == null || !go.activeSelf) return;
            _effectToken.Remove(go.GetInstanceID());
            ReturnOrdnance(go);
        }

        internal static void ReleaseEffectLater(GameObject? go, float seconds)
        {
            if (go == null) return;
            int token = 0;
            _effectToken.TryGetValue(go.GetInstanceID(), out token);
            _heldEffects.Add(new HeldEffect
            {
                Go = go,
                Until = Time.unscaledTime + (seconds > 0.1f ? seconds : 0.1f),
                Token = token
            });
        }

        static void TickPooledEffects()
        {
            if (_heldEffects.Count == 0) return;
            float now = Time.unscaledTime;
            float clock = Clock != null ? Clock.Time : 0f;
            bool rewind = _heldClock >= 0f && clock + 0.2f < _heldClock;
            _heldClock = clock;
            for (int i = _heldEffects.Count - 1; i >= 0; i--)
            {
                var held = _heldEffects[i];
                if (!rewind && now < held.Until) continue;
                _heldEffects.RemoveAt(i);
                var go = held.Go;
                if (go == null || !go.activeSelf) continue;
                int live;
                if (!_effectToken.TryGetValue(go.GetInstanceID(), out live) || live != held.Token)
                    continue;
                ReleaseEffect(go);
            }
        }

        static float _heldClock = -1f;

        internal static void ClearPooledHolds()
        {
            for (int i = 0; i < _heldEffects.Count; i++)
                ReleaseEffect(_heldEffects[i].Go);
            _heldEffects.Clear();
            _heldClock = -1f;
        }


        static readonly HashSet<int> _warmSeen = new HashSet<int>();
        static readonly List<ReplayGhost> _deferKit = new List<ReplayGhost>();

        static void QueueDeferredKit(ReplayGhost? rg)
        {
            if (rg == null || _deferKit.Contains(rg)) return;
            _deferKit.Add(rg);
        }

        static void FlushDeferredKit()
        {
            if (SpawnRush || _deferKit.Count == 0) return;
            int n = 0;
            while (_deferKit.Count > 0 && n < 2)
            {
                var rg = _deferKit[0];
                _deferKit.RemoveAt(0);
                n++;
                if (rg == null || rg.Track == null) continue;
                var go = rg.gameObject;
                if (go == null) continue;
                TryApplyRecordedLivery(go, rg.Track);
                TryApplyRecordedLoadout(go, rg.Track);
                WarmLoadout(rg.Track);
                rg.StartCoroutine(SimpleLiveryFix(go));
            }
        }

        static void WarmLoadout(ReplayObject obj)
        {
            if (string.IsNullOrEmpty(obj.Loadout)) return;
            int n = 0;
            foreach (var part in obj.Loadout.Split('|'))
            {
                var bits = part.Split(':');
                if (bits.Length < 2 || string.IsNullOrEmpty(bits[1])) continue;
                string key = bits[1];
                if (key.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (key.IndexOf("Cargo", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (key.IndexOf("6x6", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (key.IndexOf("Turret", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (key.IndexOf("Gunpod", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (key.IndexOf("Hook", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var probe = new ReplayObject { Name = key, Type = "Weapon+Missile" };
                var d = FindAnyDef(probe);
                var prefab = d != null ? GetDefPrefab(d) : null;
                if (prefab == null) prefab = PrefabFromMount(FindWeaponMount(key));
                if (IsAirframePrefab(prefab)) prefab = null;
                if (prefab != null && prefab.name.IndexOf("Tarantula", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (prefab != null && prefab.name.IndexOf("VTOL", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                n += QueuePrefab(prefab, _warmSeen);
            }
                if (n > 0)
                Log.LogDebug("Loadout warm " + obj.Name + " kinds=" + n);
        }

        static bool IsAirframePrefab(GameObject? prefab)
        {
            if (prefab == null) return false;
            var ac = FindGameType("Aircraft");
            return ac != null && prefab.GetComponentInChildren(ac, true) != null;
        }

        static int QueuePrefab(GameObject? prefab, HashSet<int> seen)
        {
            if (prefab == null || !seen.Add(prefab.GetInstanceID())) return 0;
            _warmLeft.Add((prefab, 32));
            return 1;
        }

        static GameObject? PrefabFromMount(object? mount)
        {
            if (mount == null) return null;
            if (mount is GameObject go) return go;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var f in mount.GetType().GetFields(flags))
            {
                if (f.GetValue(mount) is GameObject prefab) return prefab;
            }
            return null;
        }

        static GameObject? MakePooled(GameObject prefab)
        {
            var go = UnityEngine.Object.Instantiate(prefab, new Vector3(0f, -8000f, 0f), Quaternion.identity);
            go.SetActive(false);
            return go;
        }

        /// <summary>
        /// Finds a game definition (prefab) for the given replay object.
        /// Searches aircraft, vehicle, ship, building, and scenery definitions.
        /// </summary>
        static UnityEngine.Object? FindAnyDef(ReplayObject obj)
        {
            string key = (obj.Name ?? "") + "|" + (obj.Type ?? "");
            if (_defCache.TryGetValue(key, out var cached)) return cached;
            string t = obj.Type ?? "";
            UnityEngine.Object? found;
            if (IsFlareType(t, obj.Name))
                found = FindFlarePrefab();
            else if (IsOrdnance(t, obj.Name))
                found = FindDefInTypes(obj, "MissileDefinition", "WeaponDefinition", "BombDefinition", "UnitDefinition");
            else if (IsAircraft(t, obj.Name))
                found = FindDefInTypes(obj, "AircraftDefinition");
            else if (IsScenery(t, obj.Name))
                found = FindDefInTypes(obj, "SceneryDefinition", "BuildingDefinition", "UnitDefinition");
            else if (IsEmplacement(t, obj.Name))
                found = FindDefInTypes(obj, "VehicleDefinition", "BuildingDefinition", "UnitDefinition");
            else if (IsBuilding(t, obj.Name))
                found = FindDefInTypes(obj, "BuildingDefinition", "SceneryDefinition", "UnitDefinition");
            else if (t.IndexOf("Parachutist", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                found = FindDefInTypes(obj, "UnitDefinition", "VehicleDefinition");
                if (found == null) found = PilotDismountedPrefab();
            }
            else if (t.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                  || t.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0)
                found = FindDefInTypes(obj, "ShipDefinition", "UnitDefinition");
            else
                found = FindDefInTypes(obj, "VehicleDefinition", "UnitDefinition");
            _defCache[key] = found;
            if (found != null)
            {
                Log.LogInfo("Def " + obj.Name + " -> " + found.name + " (" + found.GetType().Name + ")");
                if (IsOrdnance(obj.Type, obj.Name))
                    DumpDefPrefabs(found);
            }
            else
                Log.LogWarning("No definition for " + obj.Name + " typ=" + obj.Type);
            return found;
        }

        static UnityEngine.Object? PilotDismountedPrefab()
        {
            var t = FindGameType("GameAssets");
            if (t == null) return null;
            var flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            object? inst = t.GetProperty("i", flags)?.GetValue(null);
            if (inst == null) inst = t.GetField("i", flags)?.GetValue(null);
            if (inst == null) return null;
            return t.GetField("pilotDismounted", flags)?.GetValue(inst) as GameObject;
        }

        /// <summary>
        /// Returns true if the object is a flare or countermeasure.
        /// Excludes flare stacks and static buildings.
        /// </summary>
        static bool IsFlareType(string? type, string? name)
        {
            string t = type ?? "";
            string n = name ?? "";
            if (n.IndexOf("Stack", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (t.IndexOf("Building", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (t.IndexOf("Static", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return t.IndexOf("Flare", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Decoy", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Chaff", StringComparison.OrdinalIgnoreCase) >= 0
                || ((n.IndexOf("Flare", StringComparison.OrdinalIgnoreCase) >= 0
                     || n.IndexOf("Chaff", StringComparison.OrdinalIgnoreCase) >= 0)
                    && t.IndexOf("Misc", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static UnityEngine.Object? _flarePrefab;

        static UnityEngine.Object? FindFlarePrefab()
        {
            if (_flarePrefab != null) return _flarePrefab;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var ej = FindGameType("FlareEjector");
            if (ej != null)
            {
                GameObject? fromLive = GrabFlareFromEjectors(ej, flags, sceneOnly: true);
                if (fromLive != null)
                {
                    _flarePrefab = fromLive;
                    Log.LogInfo("Flare-Prefab (live) " + fromLive.name);
                    return fromLive;
                }
                GameObject? fromAsset = GrabFlareFromEjectors(ej, flags, sceneOnly: false);
                if (fromAsset != null)
                {
                    _flarePrefab = fromAsset;
                    Log.LogInfo("Flare-Prefab (asset) " + fromAsset.name);
                    return fromAsset;
                }
            }
            _flarePrefab = MakeReplayFlare();
            Log.LogInfo("Flare-Prefab Fallback NOReplayFlareTpl");
            return _flarePrefab;
        }

        static GameObject? GrabFlareFromEjectors(Type ej, BindingFlags flags, bool sceneOnly)
        {
            foreach (var c in Resources.FindObjectsOfTypeAll(ej))
            {
                if (c == null) continue;
                var comp = c as Component;
                if (sceneOnly)
                {
                    if (comp == null || !comp.gameObject.scene.IsValid()) continue;
                    if (comp.GetComponentInParent<ReplayGhost>() == null) continue;
                }
                foreach (var f in c.GetType().GetFields(flags))
                {
                    if (!typeof(GameObject).IsAssignableFrom(f.FieldType)) continue;
                    var go = f.GetValue(c) as GameObject;
                    if (go == null) continue;
                    string fn = (f.Name + " " + go.name).ToLowerInvariant();
                    if (fn.IndexOf("stack", StringComparison.Ordinal) >= 0) continue;
                    if (fn.IndexOf("building", StringComparison.Ordinal) >= 0) continue;
                    if (fn.IndexOf("flare", StringComparison.Ordinal) < 0
                        && fn.IndexOf("decoy", StringComparison.Ordinal) < 0
                        && fn.IndexOf("counter", StringComparison.Ordinal) < 0)
                        continue;
                    return go;
                }
            }
            return null;
        }

        static GameObject MakeReplayFlare()
        {
            var root = new GameObject("NOReplayFlareTpl");
            UnityEngine.Object.DontDestroyOnLoad(root);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "FlareBody";
            ball.transform.SetParent(root.transform, false);
            ball.transform.localScale = new Vector3(2.2f, 2.2f, 2.2f);
            var col = ball.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            try
            {
                var rend = ball.GetComponent<Renderer>();
                var sh = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                if (rend != null && sh != null)
                {
                    var mat = new Material(sh);
                    mat.color = new Color(1f, 0.72f, 0.15f, 1f);
                    rend.sharedMaterial = mat;
                }
            }
            catch { }
            try
            {
                var light = ball.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.65f, 0.2f);
                light.range = 40f;
                light.intensity = 4f;
            }
            catch { }
            try
            {
                var trail = root.AddComponent<TrailRenderer>();
                trail.time = 1.2f;
                trail.startWidth = 0.25f;
                trail.endWidth = 0.02f;
                trail.minVertexDistance = 0.4f;
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (sh != null)
                {
                    var mat = new Material(sh);
                    mat.color = new Color(1f, 0.55f, 0.1f, 0.8f);
                    trail.sharedMaterial = mat;
                }
            }
            catch { }
            root.SetActive(false);
            return root;
        }

        static UnityEngine.Object? FindDefInTypes(ReplayObject obj, params string[] typeNames)
        {
            string name = (obj.Name ?? "").Trim();
            if (name.Length == 0) return null;
            string nlow = name.ToLowerInvariant();
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            UnityEngine.Object? contains = null;
            foreach (var tn in typeNames)
            {
                var defType = FindGameType(tn);
                if (defType == null) continue;
                foreach (var o in Resources.FindObjectsOfTypeAll(defType))
                {
                    if (o == null) continue;
                    string unitName = defType.GetField("unitName", flags)?.GetValue(o) as string
                                      ?? defType.GetField("Name", flags)?.GetValue(o) as string
                                      ?? o.name;
                    if (string.IsNullOrEmpty(unitName)) continue;
                    string ulow = unitName.ToLowerInvariant();
                    if (ulow == nlow) return o;
                    string ncmp = nlow.Replace(" ", "").Replace("-", "");
                    string ucmp = ulow.Replace(" ", "").Replace("-", "");
                    if (ucmp == ncmp) return o;
                    if ((nlow.Contains(ulow) || ulow.Contains(nlow)) && ulow.Length >= 4 && contains == null)
                        contains = o;
                }
            }
            return contains;
        }

        static void SpawnFirstGhost()
        {
            if (CurrentDoc == null) { Log.LogWarning("Zuerst F8."); return; }
            ClearGhosts();
            int n = 0;
            foreach (var obj in CurrentDoc.Objects)
            {
                if (!IsAircraft(obj.Type, obj.Name)) continue;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "NOReplay_" + obj.Name;
                go.transform.localScale = new Vector3(15f, 4f, 20f);
                var rg = go.AddComponent<ReplayGhost>();
                rg.Track = obj;
                var col = go.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                AddGhost(go);
                n++;
            }
            _ghost = _ghosts.Count > 0 ? _ghosts[0] : null;
            _followIndex = _ghosts.Count > 0 ? 0 : -1;
            Log.LogInfo("Ghosts erzeugt: " + n);
        }

        static void SpawnAllAircraft()
        {
            if (CurrentDoc == null) { Log.LogWarning("No replay."); return; }
            DumpSession("Spawn All");
            if (FindLocalNetworkPlayer() == null)
            {
                Log.LogWarning("No live player. Start an empty mission from the menu first.");
                return;
            }
            ClearGhosts();
            int skip = 0;
            foreach (var obj in CurrentDoc.Objects)
            {
                if (!ShouldQueue(obj)) { skip++; continue; }
                if (IsFlareType(obj.Type, obj.Name))
                {
                    _flareEvents.Add(obj);
                    continue;
                }
                _pendingAir.Add(obj);
            }
            Log.LogInfo("Queued units: " + _pendingAir.Count + " skip=" + skip);
        }

        static void ClearGhosts()
        {
            for (int i = 0; i < _ghosts.Count; i++)
            {
                var g = _ghosts[i];
                if (g == null) continue;
                var rg = i < _ghostComps.Count ? _ghostComps[i] : g.GetComponent<ReplayGhost>();
                if (rg != null) UnityEngine.Object.Destroy(rg);
            }
            _ghosts.Clear();
            _ghostComps.Clear();
            _ghost = null;
            _pendingAir.Clear();
            _deferKit.Clear();
            _flareEvents.Clear();
            _flareDone.Clear();
            _flareClock = -1f;
            _followIndex = -1;
            _follow = false;
            _camStayLogged = false;
            _spawnLogged = false;
            _gameSpawnDead = false;
        }


        static bool _aircraftQueued;

        internal static bool QueueBuiltinFallback(ReplayObject obj)
        {
            if (obj == null || string.IsNullOrEmpty(obj.Map)) return false;
            if (_pendingAir.Contains(obj)) return true;
            _pendingAir.Add(obj);
            return true;
        }

        static void QueueOwnAircraft()
        {
            if (_aircraftQueued || CurrentDoc == null || !InGameWorld()) return;
            _aircraftQueued = true;
            int n = 0;
            foreach (var obj in CurrentDoc.Objects)
            {
                if (obj == null || obj.Samples.Count == 0) continue;
                if (!string.IsNullOrEmpty(obj.ParentId)) continue;
                string typ = obj.Type ?? "";
                if (typ.IndexOf("GunBurst", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (typ.IndexOf("Explosion", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                bool isPilot = typ.IndexOf("Parachutist", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isContainer = typ.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0;
                if (typ.IndexOf("Misc", StringComparison.OrdinalIgnoreCase) >= 0 && !isContainer) continue;
                // Queue aircraft, vehicles, ships, dropped containers and ejected pilots.
                bool isAircraft = !isPilot && IsAircraft(obj.Type, obj.Name);
                bool isVehicle = (obj.Type ?? "").IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0
                              || (obj.Type ?? "") == "Ground";
                bool isShip = (obj.Type ?? "").IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                           || (obj.Type ?? "").IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isAircraft && !isVehicle && !isShip && !isPilot && !isContainer) continue;
                // All vehicles and ships get a ghost (no longer skipped for static).
                // They are no longer placed by the mission JSON.
                _pendingAir.Add(obj);
                n++;
            }
            Log.LogInfo("Airframes queued: " + n);
        }

        static void RestoreSpentOrdnance()
        {
            if (_spentOrd.Count == 0) return;
            float t = Clock.Time;
            for (int i = _spentOrd.Count - 1; i >= 0; i--)
            {
                var obj = _spentOrd[i];
                if (obj == null) { _spentOrd.RemoveAt(i); continue; }
                if (AlreadyGone(obj, t)) continue;
                if (t + 0.05f < TrackBorn(obj)) continue;
                if (AlreadySpawned(obj)) { _spentOrd.RemoveAt(i); continue; }
                _spentOrd.RemoveAt(i);
                if (!_pendingAir.Contains(obj))
                    _pendingAir.Add(obj);
            }
        }

        static void TickGhostSpawns()
        {
            QueueOwnAircraft();
            TickFlareEvents();
            RestoreSpentOrdnance();
            // Finish the hidden templates before the first ghost, so playback
            // activates them instead of paying Awake on a cold prefab.
            if (_openingGate && !WarmFinished())
            {
                SpawnRush = true;
                return;
            }
            if (_pendingAir.Count == 0) { SpawnRush = false; return; }
            if (FindLocalNetworkPlayer() == null)
            {
                SpawnRush = false;
                if ((Time.frameCount % 180) == 0)
                    Log.LogWarning("Spawn waiting for a live player (start a mission from the menu).");
                return;
            }
            float t = Clock.Time;
            MaybeLogMapIcons();
            int dueNow = DuePending(t);
            // A long queue defers livery, loadout and launch-fx cleanup.
            SpawnRush = _openingGate || _seekHold || dueNow > 4;
            // One new ghost, or 2 ms, whichever comes first. Awake and OnEnable
            // run inside Instantiate, so the timer includes that first-frame work.
            int made = 0;
            long rushStart = System.Diagnostics.Stopwatch.GetTimestamp();
            long rushSlice = (long)(System.Diagnostics.Stopwatch.Frequency * 0.002);
            for (int i = 0; i < _pendingAir.Count && made < 1;)
            {
                if (i > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - rushStart >= rushSlice)
                    break;
                var obj = _pendingAir[i];
                if (obj.Samples.Count == 0) { _pendingAir.RemoveAt(i); continue; }
                if (t + 0.05f < TrackBorn(obj)) { i++; continue; }
                if (AlreadyGone(obj, t)) { i++; continue; }
                if (AlreadySpawned(obj)) { _pendingAir.RemoveAt(i); continue; }
                if (SkipInvalidDuplicate(obj))
                {
                    Log.LogInfo("Ghost skip id=" + obj.Id + " " + (obj.Name ?? "")
                        + " reason=persistent id 0 was recorded again under another id");
                    _pendingAir.RemoveAt(i);
                    continue;
                }
                // A network spawn registers the unit. StartMission then walks that
                // list and crashes if the identity is not live yet. Wait until the
                // mission start has returned.
                if (!_missionStartFinished && UsesGameSpawner(obj))
                {
                    i++;
                    continue;
                }
                bool follow = _ghost == null;
                GameObject? go = null;
                if (IsFlareType(obj.Type, obj.Name))
                {
                    _pendingAir.RemoveAt(i);
                    continue;
                }
                try { go = InstantiateAircraft(obj); }
                catch (Exception ex) { Log.LogError("Instantiate " + obj.Name + ": " + ex.Message); }
                if (go == null && IsOrdnance(obj.Type, obj.Name))
                {
                    i++;
                    continue;
                }
                if (go != null)
                {
                    if (IsFlareType(obj.Type, obj.Name)) ReplayPerf.Born(LifeKind.Flare);
                    else if (IsOrdnance(obj.Type, obj.Name)) ReplayPerf.Born(LifeKind.Missile);
                    else ReplayPerf.Born(LifeKind.Unit);
                    AddGhost(go);
                    bool mapFallback = !string.IsNullOrEmpty(obj.Map);
                    if (!mapFallback && _ghost == null && !IsOrdnance(obj.Type, obj.Name)) _ghost = go;
                    // The first ghost used to call SetFollowingUnit and switch to TV.
                    // That moved the camera on its own. Selection still follows.
                    if (follow && !mapFallback && !_camStayLogged)
                    {
                        _camStayLogged = true;
                        Log.LogInfo("Camera stays, no auto-follow.");
                    }
                }
                _pendingAir.RemoveAt(i);
                made++;
                if (System.Diagnostics.Stopwatch.GetTimestamp() - rushStart >= rushSlice)
                    break;
            }
        }

        static readonly List<string> _openingLeft = new List<string>();
        static readonly HashSet<string> _openingSkipped = new HashSet<string>();
        static float _hurryAt;

        static int DuePending(float t)
        {
            int n = 0;
            for (int i = 0; i < _pendingAir.Count; i++)
            {
                var obj = _pendingAir[i];
                if (obj == null || OpeningSkipped(obj)) continue;
                if (t + 0.05f < TrackBorn(obj)) continue;
                if (AlreadyGone(obj, t)) continue;
                n++;
            }
            return n;
        }

        static bool AlreadyGone(ReplayObject obj, float t)
        {
            return obj.RemovedAt >= 0f && t + 0.0001f >= obj.RemovedAt;
        }

        static void TickSeekHold()
        {
            if (!_seekHold || CurrentDoc == null) return;
            Clock.Paused = true;
            if (DuePending(Clock.Time) == 0 || Time.unscaledTime >= _seekHoldUntil)
            {
                _seekHold = false;
                if (_seekResume && !_openingGate)
                    Clock.Paused = false;
            }
        }

        static void TickOpeningLoad()
        {
            if (!_openingGate || CurrentDoc == null) return;
            bool canSpawn = InGameWorld() && FindLocalNetworkPlayer() != null;
            if (canSpawn && _openingArm < 0f) _openingArm = Time.unscaledTime;
            if (canSpawn && Time.unscaledTime >= _hurryAt)
            {
                _hurryAt = Time.unscaledTime + 0.25f;
                ReplayStaticHandler.Hurry();
            }
            if (canSpawn) TickWarm();
            if (OpeningLoaded())
            {
                ReleaseOpening("ready");
                return;
            }
            if (_openingArm >= 0f && Time.unscaledTime - _openingArm > 25f)
            {
                LogOpeningStuck();
                ReleaseOpening("timeout");
            }
        }

        static void ReleaseOpening(string why)
        {
            if (!_openingGate) return;
            ParkWarming();
            _openingGate = false;
            Log.LogInfo("Opening load " + why);
            if (_playAfterOpen)
            {
                _playAfterOpen = false;
                _holdClock = false;
                Clock.Paused = false;
            }
        }

        static bool OpeningLoaded()
        {
            if (CurrentDoc == null || !InGameWorld()) return false;
            if (FindLocalNetworkPlayer() == null) return false;
            if (!_aircraftQueued) return false;
            if (!_missionStartFinished && !_missionStartFailed) return false;
            if (!ReplayStaticHandler.Started) return false;
            if (!WarmFinished()) return false;
            LoadCounts(0f, out int due, out int ready);
            return ready >= due;
        }

        internal static int LoadPercent(float t)
        {
            LoadCounts(t, out int due, out int ready);
            if (due <= 0) return _openingGate ? 0 : 100;
            int pct = ready * 100 / due;
            if (pct >= 100 && _openingGate && !OpeningLoaded()) return 99;
            return pct > 100 ? 100 : pct;
        }

        static void LoadCounts(float t, out int due, out int ready)
        {
            int pendingDue = 0;
            for (int i = 0; i < _pendingAir.Count; i++)
            {
                var obj = _pendingAir[i];
                if (obj == null || OpeningSkipped(obj)) continue;
                if (t + 0.05f < TrackBorn(obj)) continue;
                if (AlreadyGone(obj, t)) continue;
                pendingDue++;
            }
            int spawnedDue = 0;
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var obj = _ghostComps[i]?.Track;
                if (obj == null) continue;
                if (t + 0.05f < TrackBorn(obj)) continue;
                spawnedDue++;
            }
            int bound = ReplayStaticHandler.Bound;
            int waiting = 0;
            if (ReplayStaticHandler.Started)
            {
                ReplayStaticHandler.CopyWaiting(_openingLeft);
                for (int i = 0; i < _openingLeft.Count; i++)
                {
                    if (_openingSkipped.Contains("static:" + _openingLeft[i])) continue;
                    waiting++;
                }
            }
            int pendingStatics = ReplayStaticHandler.Started ? 0 : StaticExpect();
            due = pendingDue + spawnedDue + bound + waiting + pendingStatics;
            ready = spawnedDue + bound;
        }

        static bool OpeningSkipped(ReplayObject obj)
        {
            if (_openingSkipped.Count == 0) return false;
            string id = obj.Id ?? obj.Name ?? "";
            return id.Length > 0 && _openingSkipped.Contains(id);
        }

        static int StaticExpect()
        {
            if (_staticExpect >= 0) return _staticExpect;
            int n = 0;
            if (CurrentDoc != null)
            {
                foreach (var o in CurrentDoc.Objects)
                {
                    if (o == null) continue;
                    if (!string.IsNullOrEmpty(o.Map)) { n++; continue; }
                    string typ = o.Type ?? "";
                    if (typ.IndexOf("Building", StringComparison.OrdinalIgnoreCase) >= 0
                        || typ.IndexOf("Scenery", StringComparison.OrdinalIgnoreCase) >= 0)
                        n++;
                }
            }
            _staticExpect = n;
            return n;
        }

        static void LogOpeningStuck()
        {
            _openingSkipped.Clear();
            int shown = 0;
            var sb = new System.Text.StringBuilder("Opening load timeout. Still due at t=0:");
            for (int i = 0; i < _pendingAir.Count; i++)
            {
                var obj = _pendingAir[i];
                if (obj == null) continue;
                if (0.05f < TrackBorn(obj)) continue;
                string id = obj.Id ?? obj.Name ?? "";
                if (id.Length > 0) _openingSkipped.Add(id);
                if (shown >= 16) continue;
                sb.Append(" [").Append(obj.Name ?? "?").Append(" id=").Append(obj.Id ?? "").Append(']');
                shown++;
            }
            ReplayStaticHandler.CopyWaiting(_openingLeft);
            for (int i = 0; i < _openingLeft.Count; i++)
            {
                _openingSkipped.Add("static:" + _openingLeft[i]);
                if (shown >= 24) continue;
                sb.Append(" static ").Append(_openingLeft[i]);
                shown++;
            }
            if (shown == 0) sb.Append(" (none listed)");
            Log.LogWarning(sb.ToString());
        }

        static bool SkipInvalidDuplicate(ReplayObject obj)
        {
            if (CurrentDoc == null || !IsAircraft(obj.Type, obj.Name)) return false;
            bool other = false;
            foreach (var o in CurrentDoc.Objects)
            {
                if (o == null || ReferenceEquals(o, obj)) continue;
                if (!IsAircraft(o.Type, o.Name)) continue;
                if (!string.Equals(o.Name, obj.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(o.Id, obj.Id, StringComparison.OrdinalIgnoreCase)) continue;
                other = true;
                break;
            }
            return GhostTrack.SkipInvalidDuplicate(obj.Id, other);
        }

        static bool AlreadySpawned(ReplayObject obj)
        {
            string id = obj.Id ?? "";
            string name = obj.Name ?? "";
            for (int i = 0; i < _ghosts.Count; i++)
            {
                var g = _ghosts[i];
                if (g == null) continue;
                var rg = g.GetComponent<ReplayGhost>();
                if (rg == null || rg.Track == null) continue;
                if (!string.IsNullOrEmpty(id) && rg.Track.Id == id) return true;
                if (IsAircraft(obj.Type, obj.Name) && rg.Track.Name == name && rg.Track.Id == id) return true;
            }
            return false;
        }

        static int _flareFxLog;


        static int _flareSide;


        static void PlayFlareEjectSound(GameObject host, Transform launch)
        {
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var ejectType = FindGameType("FlareEjector");
            if (ejectType == null) return;
            var ejectors = host.GetComponentsInChildren(ejectType, true);
            if (ejectors == null || ejectors.Length == 0) return;
            object? clip = null;
            float vol = 1f;
            foreach (var ej in ejectors)
            {
                clip = ej.GetType().GetField("ejectionSound", flags)?.GetValue(ej);
                var v = ej.GetType().GetField("ejectionVolume", flags)?.GetValue(ej);
                if (v is float f && f > 0f) vol = f;
                if (clip != null) break;
            }
            if (clip == null) return;
            var at = Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule")
                     ?? FindGameType("AudioSource");
            if (at == null) return;
            // Prefer the source the ejector already uses; only create if missing, then assign mixer like the game.
            var src = launch.gameObject.GetComponent(at);
            bool created = false;
            if (src == null)
            {
                src = launch.gameObject.AddComponent(at);
                created = true;
            }
            if (src == null) return;
            try
            {
                if (created)
                {
                    var sm = FindGameType("SoundManager");
                    object? mixer = null;
                    if (sm != null)
                    {
                        var inst = sm.GetProperty("i", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
                        mixer = inst?.GetType().GetField("EffectsMixer")?.GetValue(inst);
                    }
                    if (mixer != null)
                        src.GetType().GetProperty("outputAudioMixerGroup")?.SetValue(src, mixer);
                    src.GetType().GetProperty("spatialBlend")?.SetValue(src, 1f);
                    src.GetType().GetProperty("dopplerLevel")?.SetValue(src, 0f);
                    src.GetType().GetProperty("minDistance")?.SetValue(src, 5f);
                    src.GetType().GetProperty("maxDistance")?.SetValue(src, 40f);
                }
                src.GetType().GetProperty("mute")?.SetValue(src, false);
                var playOne = src.GetType().GetMethod("PlayOneShot", new[] { clip.GetType(), typeof(float) })
                           ?? src.GetType().GetMethod("PlayOneShot", new[] { clip.GetType() });
                if (playOne != null)
                {
                    if (playOne.GetParameters().Length == 2)
                        playOne.Invoke(src, new object[] { clip, vol });
                    else
                        playOne.Invoke(src, new object[] { clip });
                }
            }
            catch { }
        }

        static void SpawnFlareOrb(Vector3 pos)
        {
            var go = new GameObject("NOReplay_Flare");
            go.transform.position = pos;
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 2.4f;
            trail.startWidth = 0.35f;
            trail.endWidth = 0.02f;
            trail.minVertexDistance = 0.05f;
            var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (sh != null)
            {
                var m = new Material(sh);
                m.color = new Color(1f, 0.55f, 0.1f, 1f);
                trail.material = m;
            }
            trail.startColor = new Color(1f, 0.7f, 0.2f, 1f);
            trail.endColor = new Color(1f, 0.3f, 0f, 0f);
            go.transform.position = pos + Vector3.down * 0.4f;
            UnityEngine.Object.Destroy(go, 3.2f);
        }

        static int BurstFlareParticles(GameObject host)
        {
            int n = 0;
            var pt = Type.GetType("UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule")
                     ?? FindGameType("ParticleSystem");
            if (pt == null) return 0;
            var play = pt.GetMethod("Play", new[] { typeof(bool) }) ?? pt.GetMethod("Play", Type.EmptyTypes);
            var emit = pt.GetMethod("Emit", new[] { typeof(int) });
            foreach (var c in host.GetComponentsInChildren(pt, true))
            {
                if (c == null) continue;
                string nm = (c.name + " " + c.gameObject.name).ToLowerInvariant();
                bool hit = nm.IndexOf("flare", StringComparison.Ordinal) >= 0
                        || nm.IndexOf("decoy", StringComparison.Ordinal) >= 0
                        || nm.IndexOf("counter", StringComparison.Ordinal) >= 0
                        || nm.IndexOf("cmfx", StringComparison.Ordinal) >= 0
                        || nm.IndexOf("chaff", StringComparison.Ordinal) >= 0;
                if (!hit)
                {
                    var parent = (c as Component)?.transform.parent;
                    if (parent != null)
                    {
                        string pn = parent.name.ToLowerInvariant();
                        hit = pn.IndexOf("flare", StringComparison.Ordinal) >= 0
                           || pn.IndexOf("counter", StringComparison.Ordinal) >= 0;
                    }
                }
                if (!hit) continue;
                try
                {
                    if (play != null && play.GetParameters().Length == 1)
                        play.Invoke(c, new object[] { true });
                    else
                        play?.Invoke(c, null);
                    emit?.Invoke(c, new object[] { 12 });
                    n++;
                }
                catch { }
            }
            if (n == 0 && _flareFxLog < 4)
            {
                _flareFxLog++;
                Log.LogInfo("Flare FX found no flare particle system on " + host.name);
            }
            return n;
        }

        static bool UsesGameSpawner(ReplayObject obj)
        {
            string t = obj.Type ?? "";
            if (IsScenery(t, obj.Name) || IsAircraft(t, obj.Name) || IsFlareType(obj.Type, obj.Name))
                return false;
            return true;
        }

        static GameObject? InstantiateAircraft(ReplayObject obj)
        {
            long stamp = Plugin.PerfLog ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            GameObject? made = null;
            try
            {
                made = InstantiateAircraftBody(obj);
                return made;
            }
            finally
            {
                if (stamp != 0)
                {
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - stamp) * 1000.0
                        / System.Diagnostics.Stopwatch.Frequency;
                    ReplayPerf.NoteSpawn(ms);
                }
            }
        }

        static GameObject? InstantiateAircraftBody(ReplayObject obj)
        {
            ReplaySample s;
            if (!obj.TrySample(Clock.Time, out s))
            {
                if (obj.Samples.Count == 0) return null;
                s = obj.Samples[0];
            }
            Vector3 pos = GlobalToLocal(s.X, s.Y, s.Z);
            Quaternion rot;
            if (s.HasQuat)
                rot = new Quaternion(s.Qx, s.Qy, s.Qz, s.Qw);
            else if (obj.Samples.Count > 0 && obj.Samples[0].HasQuat)
                rot = new Quaternion(obj.Samples[0].Qx, obj.Samples[0].Qy, obj.Samples[0].Qz, obj.Samples[0].Qw);
            else
                rot = Quaternion.Euler(-s.Pitch, s.Yaw, -s.Roll);
            var def = FindAnyDef(obj);

            GameObject? go = null;
            bool flare = IsFlareType(obj.Type, obj.Name);
            bool aircraft = IsAircraft(obj.Type ?? "", obj.Name)
                || (def != null && def.GetType().Name.IndexOf("Aircraft", StringComparison.OrdinalIgnoreCase) >= 0);
            bool ordnance = !aircraft && IsOrdnance(obj.Type, obj.Name);
            bool visualOnly = IsScenery(obj.Type, obj.Name);
            bool pilotPrefab = (obj.Type ?? "").IndexOf("Parachutist", StringComparison.OrdinalIgnoreCase) >= 0
                && def is GameObject;
            if (ordnance && !flare)
                go = TryGameSpawnMissile(obj, def, pos, rot);
            else if (aircraft || pilotPrefab)
                go = InstantiatePrefab(obj, def, pos, rot);
            else if (!visualOnly && !_gameSpawnDead)
                go = TryGameSpawn(obj, def, pos, rot);
            if (go == null)
                go = InstantiatePrefab(obj, def, pos, rot);
            if (go == null) return null;
            go.SetActive(true);

            go.name = "NOReplay_" + (obj.Name ?? obj.Id);
            if (aircraft)
                Log.LogDebug("Ghost " + go.name + " id=" + (obj.Id ?? "")
                    + " samples=" + obj.Samples.Count
                    + " pilot=" + (string.IsNullOrEmpty(obj.Pilot) ? "-" : obj.Pilot)
                    + " pos=" + pos.ToString("0.#"));
            if (!flare && !ordnance) SilenceAiOnly(go);
            if (visualOnly)
            {
                var rends = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                    if (rends[i] != null) rends[i].enabled = true;
            }
            var rg = go.GetComponent<ReplayGhost>();
            if (rg == null) rg = go.AddComponent<ReplayGhost>();
            rg.Adopt(obj);
            string kind = obj.Type ?? "";
            bool ship = kind.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                || kind.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0
                || kind.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0;
            bool vehicle = !aircraft && !ship && !ordnance && !flare && !visualOnly && !pilotPrefab;
            if (aircraft)
            {
                if (SpawnRush)
                    QueueDeferredKit(rg);
                else
                {
                    TryApplyRecordedLivery(go, obj);
                    TryApplyRecordedLoadout(go, obj);
                    WarmLoadout(obj);
                }
                ApplyHq(go, obj.Coalition);
                try { TryRegisterGhostOnMap(go, false); } catch { }
                if (!SpawnRush)
                    rg.StartCoroutine(SimpleLiveryFix(go));
            }
            else if (ship || vehicle)
            {
                ApplyHq(go, obj.Coalition);
                try { TryRegisterGhostOnMap(go, false); } catch { }
            }
            bool parachutist = (obj.Type ?? "").IndexOf("Parachutist", StringComparison.OrdinalIgnoreCase) >= 0;
            if (parachutist)
            {
                try { TryRegisterGhostOnMap(go, false); }
                catch (Exception ex) { LogOnce("Pilot map fail " + go.name, "Pilot map " + go.name + " " + ex.Message, true); }
                LogOnce("Pilot map " + go.name, "Pilot map " + go.name, false);
            }
            if (ordnance && !flare)
            {
                ApplyHq(go, obj.Coalition);
                StripCameras(go);
            }
            return go;
        }

        static void StripCameras(GameObject go)
        {
            foreach (var cam in go.GetComponentsInChildren<Camera>(true))
            {
                if (cam == null) continue;
                cam.enabled = false;
                cam.gameObject.tag = "Untagged";
            }
            var listen = Type.GetType("UnityEngine.AudioListener, UnityEngine.AudioModule");
            if (listen == null) return;
            foreach (var c in go.GetComponentsInChildren(listen, true))
            {
                if (c is Behaviour b) b.enabled = false;
            }
        }


        static bool WarmFinished()
        {
            return _warmCollected && _warmQueue.Count == 0 && _warming == null;
        }

        static void ClearWarm()
        {
            if (_warming != null)
            {
                UnityEngine.Object.Destroy(_warming);
                _warming = null;
            }
            foreach (var kv in _warmReady)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            _warmReady.Clear();
            _warmQueue.Clear();
            _modelSeen.Clear();
            _warmOwner.Clear();
            _warmCollected = false;
            _warmTypes = 0;
            _warmMs = 0;
        }

        static void CollectWarm()
        {
            _warmCollected = true;
            if (CurrentDoc == null) return;
            var hulls = new List<GameObject>();
            var rounds = new List<GameObject>();
            var roundCount = new Dictionary<int, int>();
            foreach (var obj in CurrentDoc.Objects)
            {
                if (obj == null) continue;
                string typ = obj.Type ?? "";
                bool aircraft = IsAircraft(typ, obj.Name);
                bool ship = typ.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0;
                bool vehicle = typ.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ == "Ground";
                bool missile = IsOrdnance(typ, obj.Name) && !IsFlareType(typ, obj.Name);
                if (!aircraft && !ship && !vehicle && !missile) continue;
                var def = FindAnyDef(obj);
                if (def == null) continue;
                var prefab = GetDefPrefab(def);
                if (prefab == null) continue;
                int id = prefab.GetInstanceID();
                if (missile)
                {
                    if (!roundCount.ContainsKey(id))
                    {
                        roundCount[id] = 0;
                        rounds.Add(prefab);
                    }
                    roundCount[id]++;
                }
                else if (_modelSeen.Add(id))
                    hulls.Add(prefab);
            }
            int n = 0;
            for (int i = 0; i < hulls.Count && n < 48; i++)
            {
                _warmQueue.Add(hulls[i]);
                n++;
            }
            for (int i = 0; i < rounds.Count && n < 48; i++)
            {
                var prefab = rounds[i];
                if (roundCount[prefab.GetInstanceID()] < 2) continue;
                if (!_modelSeen.Add(prefab.GetInstanceID())) continue;
                _warmQueue.Add(prefab);
                n++;
            }
            var flareObj = FindFlarePrefab();
            GameObject? flare = flareObj as GameObject;
            if (flare == null && flareObj != null)
                flare = GetDefPrefab(flareObj);
            if (flare != null && n < 48 && _modelSeen.Add(flare.GetInstanceID()))
                _warmQueue.Add(flare);
        }

        static void TickWarm()
        {
            if (CurrentDoc == null) return;
            if (!_warmCollected) CollectWarm();
            if (_warming != null)
                ParkWarming();
            if (_warmQueue.Count == 0)
            {
                if (_warmTypes > 0 && Plugin.PerfLog)
                {
                    Log.LogInfo("Perf warm types=" + _warmTypes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " ms=" + _warmMs.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
                    _warmTypes = 0;
                }
                return;
            }
            var prefab = _warmQueue[0];
            _warmQueue.RemoveAt(0);
            if (prefab == null) return;
            long t0 = Plugin.PerfLog ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var go = UnityEngine.Object.Instantiate(prefab, new Vector3(0f, -8000f, 0f), Quaternion.identity);
            go.name = "NOReplay_Warm";
            go.hideFlags = HideFlags.HideAndDontSave;
            go.SetActive(true);
            if (t0 != 0)
                _warmMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
            _warmOwner[go.GetInstanceID()] = prefab.GetInstanceID();
            _warming = go;
            _warmTypes++;
        }

        static void ParkWarming()
        {
            if (_warming == null) return;
            // Root only. Then force the boarding ladder back off, in case Start turned it on.
            ReplayGhost.HideLoadoutProps(_warming);
            _warming.SetActive(false);
            int id;
            if (_warmOwner.TryGetValue(_warming.GetInstanceID(), out id))
                _warmReady[id] = _warming;
            _warming = null;
        }

        static readonly Dictionary<int, int> _warmOwner = new Dictionary<int, int>();

        static GameObject? TakeWarm(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            int id = prefab.GetInstanceID();
            if (!_warmReady.TryGetValue(id, out var go) || go == null)
                return null;
            // First unit of this type is the instance that already paid Awake and Start.
            // Later units instantiate the prefab, whose shaders are already uploaded.
            // Root only, so a ladder left inactive stays inactive.
            _warmReady.Remove(id);
            go.hideFlags = HideFlags.None;
            go.transform.SetPositionAndRotation(pos, rot);
            go.SetActive(true);
            return go;
        }

        static GameObject? InstantiatePrefab(ReplayObject obj, UnityEngine.Object? def, Vector3 pos, Quaternion rot)
        {
            if (def == null) return null;
            var prefab = GetDefPrefab(def);
            if (prefab == null) return null;
            var pooled = TakePooled(prefab, pos, rot);
            if (pooled != null) return pooled;
            var warm = TakeWarm(prefab, pos, rot);
            if (warm != null) return warm;
            return UnityEngine.Object.Instantiate(prefab, pos, rot);
        }

        static GameObject? GetDefPrefab(UnityEngine.Object def)
        {
            if (def is GameObject direct) return direct;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var t = def.GetType();
            GameObject? best = t.GetField("unitPrefab", flags)?.GetValue(def) as GameObject
                ?? t.GetField("prefab", flags)?.GetValue(def) as GameObject
                ?? t.GetField("modelPrefab", flags)?.GetValue(def) as GameObject;
            if (best != null) return best;
            GameObject? any = null;
            foreach (var f in t.GetFields(flags))
            {
                if (!typeof(GameObject).IsAssignableFrom(f.FieldType)) continue;
                var go = f.GetValue(def) as GameObject;
                if (go == null) continue;
                string n = (f.Name + " " + go.name).ToLowerInvariant();
                if (n.IndexOf("inflight", StringComparison.Ordinal) >= 0
                    || n.IndexOf("world", StringComparison.Ordinal) >= 0
                    || n.IndexOf("visual", StringComparison.Ordinal) >= 0
                    || n.IndexOf("model", StringComparison.Ordinal) >= 0
                    || n.IndexOf("prefab", StringComparison.Ordinal) >= 0)
                    return go;
                if (any == null) any = go;
            }
            return any;
        }

        static bool _dumpedMissileDef;

        static void DumpDefPrefabs(UnityEngine.Object def)
        {
            if (!RecordConfig.EnableLogging) return;
            if (_dumpedMissileDef) return;
            _dumpedMissileDef = true;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var t = def.GetType();
            var sb = new System.Text.StringBuilder("MissileDef-Felder " + t.Name + "/" + def.name + ":");
            foreach (var f in t.GetFields(flags))
            {
                object? v = null;
                try { v = f.GetValue(def); } catch { }
                if (v == null) continue;
                sb.Append(' ').Append(f.Name).Append('=').Append(v is GameObject g ? g.name : v.GetType().Name);
            }
            Log.LogInfo(sb.ToString());
        }

        static void SilenceAiOnly(GameObject go)
        {
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
            {
                rb.isKinematic = true;
                rb.detectCollisions = false;
            }
            foreach (var beh in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (beh == null || beh is ReplayGhost) continue;
                string tn = beh.GetType().Name;
                if (tn == "RotorShaft" || tn == "SwashRotor" || tn == "TurbineEngine" || tn == "LandingGear")
                    continue;
                if (tn.IndexOf("LOD", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tn.IndexOf("Cull", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tn.IndexOf("Visib", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tn.IndexOf("Sleep", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tn.IndexOf("Renderer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (tn == "Unit" || tn == "NetworkIdentity" || tn == "NetworkBehaviour")
                    continue;
                if (tn == "Aircraft")
                {
                    beh.enabled = false;
                    continue;
                }
                bool mute = tn.IndexOf("AI", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Pilot", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Autopilot", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Task", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Mission", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Eject", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn == "Parachute"
                            || tn == "CargoDeploymentSystem"
                            || tn.IndexOf("Damage", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Health", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Wreck", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Flight", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Designat", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Target", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Searchlight", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Gun", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Launcher", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Warhead", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Fuze", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Explod", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Turret", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Hardpoint", StringComparison.OrdinalIgnoreCase) >= 0
                            || tn.IndexOf("Seeker", StringComparison.OrdinalIgnoreCase) >= 0;
                if (mute) beh.enabled = false;
            }
            KillLaserBeams(go);
        }

        internal static void KillLaserBeams(GameObject go)
        {
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var lt = FindGameType("Laser");
            int found = 0;
            if (lt != null)
            {
                foreach (var c in go.GetComponentsInChildren(lt, true))
                {
                    if (c == null) continue;
                    found++;
                    try
                    {
                        if (c is Behaviour b) b.enabled = false;
                        var beam = lt.GetField("beamRenderer", flags)?.GetValue(c) as Renderer;
                        if (beam != null) beam.enabled = false;
                        var muz = lt.GetField("muzzleParticles", flags)?.GetValue(c) as Array;
                        if (muz != null)
                        {
                            foreach (var p in muz)
                            {
                                if (p == null) continue;
                                try { p.GetType().GetMethod("Stop", Type.EmptyTypes)?.Invoke(p, null); } catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            if (RecordConfig.EnableLogging
                && (go.name.IndexOf("LFD", StringComparison.OrdinalIgnoreCase) >= 0
                || go.name.IndexOf("Cursor", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Log.LogInfo("KillLaser " + go.name + " found=" + found);
                var kids = go.GetComponentsInChildren<Transform>(true);
                for (int k = 0; k < kids.Length; k++)
                {
                    var tr = kids[k];
                    if (tr == null) continue;
                    var comps = tr.GetComponents<Component>();
                    string cn = "";
                    for (int c = 0; c < comps.Length; c++)
                        if (comps[c] != null) cn += comps[c].GetType().Name + ",";
                    Log.LogInfo("  LFD-child " + tr.name + " [" + cn + "]");
                }
            }
            var ldt = FindGameType("LaserDesignator");
            if (ldt != null)
            {
                foreach (var c in go.GetComponentsInChildren(ldt, true))
                {
                    if (c == null) continue;
                    if (c is Behaviour b) b.enabled = false;
                }
            }
            foreach (var tr in go.GetComponentsInChildren<Transform>(true))
            {
                if (tr == null) continue;
                if (string.Equals(tr.name, "beam", StringComparison.OrdinalIgnoreCase))
                    tr.gameObject.SetActive(false);
            }
            var lrType = FindGameType("LineRenderer")
                         ?? Type.GetType("UnityEngine.LineRenderer, UnityEngine.CoreModule");
            if (lrType != null)
            {
                foreach (var c in go.GetComponentsInChildren(lrType, true))
                {
                    if (c == null) continue;
                    if (c is Behaviour b) b.enabled = false;
                    if (c is Renderer r) r.enabled = false;
                    UnityEngine.Object.Destroy(c);
                }
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = (r.name ?? "") + " " + (r.sharedMaterial != null ? r.sharedMaterial.name : "");
                if (n.IndexOf("laser", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("beam", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("lase", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("lrf", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("designat", StringComparison.OrdinalIgnoreCase) >= 0)
                    r.enabled = false;
            }
        }

        static object? MakeGlobalPos(ReplayObject obj)
        {
            ReplaySample s;
            if (!obj.TrySample(Clock.Time, out s))
            {
                if (obj.Samples.Count == 0) return null;
                s = obj.Samples[0];
            }
            var gpType = FindGameType("GlobalPosition");
            if (gpType == null) return null;
            try { return Activator.CreateInstance(gpType, s.X, s.Y, s.Z); }
            catch
            {
                try { return Activator.CreateInstance(gpType, new Vector3(s.X, s.Y, s.Z)); }
                catch { return null; }
            }
        }

        static object? MakeLoadout()
        {
            var t = FindGameType("Loadout");
            if (t == null) return null;
            try { return Activator.CreateInstance(t); }
            catch { return null; }
        }

        static object? MakeLivery()
        {
            var t = FindGameType("LiveryKey");
            if (t == null) return null;
            try { return Activator.CreateInstance(t, 0); }
            catch { return null; }
        }

        static void TryApplyRecordedLoadout(GameObject go, ReplayObject? obj)
        {
            if (obj == null || string.IsNullOrEmpty(obj.Loadout)) return;
            var rg = go.GetComponent<ReplayGhost>() ?? go.GetComponentInChildren<ReplayGhost>(true);
            if (rg != null && rg.LoadoutAlreadyApplied(obj.Loadout))
            {
                SilenceGhostWeapons(go);
                return;
            }
            var act = FindGameType("Aircraft");
            var wmT = FindGameType("WeaponManager");
            var loadT = FindGameType("Loadout");
            if (act == null || wmT == null || loadT == null) return;
            var ac = go.GetComponent(act) ?? go.GetComponentInChildren(act, true);
            var wm = go.GetComponent(wmT) ?? go.GetComponentInChildren(wmT, true);
            if (ac == null || wm == null) return;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var sets = wmT.GetField("hardpointSets", flags)?.GetValue(wm) as Array;
            if (sets == null || sets.Length == 0) return;
            var slots = new Dictionary<int, string>();
            foreach (var part in obj.Loadout.Split('|'))
            {
                var bits = part.Split(':');
                if (bits.Length < 2 || !int.TryParse(bits[0], out int idx)) continue;
                if (!string.IsNullOrEmpty(bits[1])) slots[idx] = bits[1];
            }
            object? loadout;
            try { loadout = Activator.CreateInstance(loadT); }
            catch { return; }
            var weapons = loadT.GetField("weapons", flags)?.GetValue(loadout);
            var add = weapons?.GetType().GetMethod("Add");
            if (weapons == null || add == null) return;
            int filled = 0;
            for (int i = 0; i < sets.Length; i++)
            {
                object? mount = null;
                if (slots.TryGetValue(i, out var key))
                {
                    mount = FindWeaponMount(key);
                    if (mount != null) filled++;
                }
                add.Invoke(weapons, new object?[] { mount });
            }
            try { act.GetProperty("Networkloadout", flags)?.SetValue(ac, loadout); } catch { }
            try { wmT.GetMethod("SpawnWeapons", flags)?.Invoke(wm, null); } catch { }
            // SpawnWeapons -> SetStationActive -> Turret.SetManual turns Turret back on.
            SilenceGhostWeapons(go);
            if (rg == null)
                rg = go.GetComponent<ReplayGhost>() ?? go.GetComponentInChildren<ReplayGhost>(true);
            if (rg != null)
            {
                rg.MarkLoadoutApplied(obj.Loadout);
                rg.InvalidateGuns();
                rg.EnsureGunsCurrent(true);
            }
            Log.LogDebug("Loadout " + obj.Loadout + " stations=" + sets.Length + " set=" + filled + " -> " + go.name);
        }

        static void SilenceGhostWeapons(GameObject go)
        {
            if (go == null) return;
            var turrets = go.GetComponentsInChildren<Turret>(true);
            for (int i = 0; i < turrets.Length; i++)
            {
                if (turrets[i] != null) turrets[i].enabled = false;
            }
            var guns = go.GetComponentsInChildren<Gun>(true);
            for (int i = 0; i < guns.Length; i++)
            {
                if (guns[i] is Behaviour b) b.enabled = false;
            }
        }

        static object? FindWeaponMount(string key)
        {
            var enc = FindGameType("Encyclopedia");
            if (enc == null) return null;
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var lookup = enc.GetField("WeaponLookup", flags)?.GetValue(null);
            if (lookup == null) return null;
            var tryGet = lookup.GetType().GetMethod("TryGetValue");
            if (tryGet == null) return null;
            var args = new object?[] { key, null };
            try
            {
                if (tryGet.Invoke(lookup, args) is bool ok && ok) return args[1];
            }
            catch { }
            return null;
        }

        static void TryApplyRecordedLivery(GameObject go, ReplayObject? obj)
        {
            var act = FindGameType("Aircraft");
            if (act == null) return;
            var ac = go.GetComponent(act) ?? go.GetComponentInChildren(act, true);
            if (ac == null) return;
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var keyT = FindGameType("LiveryKey");
                if (keyT == null) return;
                object? key = null;
                string raw = obj?.Livery ?? "";
                int c = raw.IndexOf(':');
                string kind = c < 0 ? raw : raw.Substring(0, c);
                string rest = c < 0 ? "" : raw.Substring(c + 1);
                if (kind.Equals("Workshop", StringComparison.OrdinalIgnoreCase) && rest.Length > 0)
                {
                    var enumT = keyT.GetNestedType("KeyType");
                    object workshop = Enum.Parse(enumT, "Workshop");
                    key = Activator.CreateInstance(keyT, workshop, 0, rest);
                }
                else if (kind.Equals("AppData", StringComparison.OrdinalIgnoreCase) && rest.Length > 0)
                {
                    var enumT = keyT.GetNestedType("KeyType");
                    object app = Enum.Parse(enumT, "AppData");
                    key = Activator.CreateInstance(keyT, app, 0, rest);
                }
                else
                {
                    int idx = 0;
                    if (!int.TryParse(rest, out idx))
                    {
                        try
                        {
                            var def = act.GetField("definition", flags)?.GetValue(ac);
                            var parms = def?.GetType().GetField("aircraftParameters", flags)?.GetValue(def);
                            object? fac = null;
                            var hq = act.GetProperty("NetworkHQ", flags)?.GetValue(ac);
                            fac = hq?.GetType().GetField("faction", flags)?.GetValue(hq);
                            var r = parms?.GetType().GetMethod("GetFirstLiveryForFaction")
                                ?.Invoke(parms, new object?[] { fac });
                            if (r is int i) idx = i;
                        }
                        catch { }
                    }
                    key = Activator.CreateInstance(keyT, idx);
                }
                if (key == null) return;
                try { act.GetMethod("SetLiveryKey")?.Invoke(ac, new object[] { key, true }); } catch { }
                var lbT = FindGameType("LiveryBehaviour");
                if (lbT == null) return;
                var lb = go.GetComponent(lbT) ?? go.GetComponentInChildren(lbT, true)
                         ?? go.AddComponent(lbT);
                try { lbT.GetMethod("Setup")?.Invoke(lb, new object[] { ac, key }); } catch { }
                try { lbT.GetMethod("SetKey")?.Invoke(lb, new object[] { key }); } catch { }
                if (!string.IsNullOrEmpty(raw))
                    Log.LogDebug("Livery " + raw + " -> " + go.name);
            }
            catch (Exception ex)
            {
                Log.LogWarning("Livery: " + ex.Message);
            }
        }

        static void ApplyHq(GameObject go, string? coal)
        {
            if (go == null || string.IsNullOrEmpty(coal)) return;
            var hq = GetHq(coal);
            if (hq == null) return;
            var unit = FindUnitOn(go);
            if (unit == null) return;
            try
            {
                unit.GetType().GetProperty("NetworkHQ", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.SetValue(unit, hq);
                Log.LogDebug("Faction " + go.name + " -> " + FactionName(coal));
            }
            catch { }
        }

        static bool _mapIconsLogged;
        static float _mapIconLogAt = -1f;
        static readonly Dictionary<string, object?> _hqCache = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> _logOnce = new HashSet<string>(StringComparer.Ordinal);

        internal static void ClearHqCache()
        {
            _hqCache.Clear();
        }

        internal static void ResetMapIconLog()
        {
            _mapIconsLogged = false;
            _mapIconLogAt = -1f;
        }

        static void MaybeLogMapIcons()
        {
            if (_mapIconsLogged || _ghostComps.Count == 0) return;
            if (_mapIconLogAt < 0f) _mapIconLogAt = Time.unscaledTime + 8f;
            if (Time.unscaledTime < _mapIconLogAt) return;
            _mapIconsLogged = true;
            int air = 0, ship = 0, veh = 0, bld = 0;
            int airI = 0, shipI = 0, vehI = 0, bldI = 0;
            var iconType = FindGameType("UnitMapIcon");
            UnityEngine.Object[] icons = iconType != null
                ? Resources.FindObjectsOfTypeAll(iconType)
                : Array.Empty<UnityEngine.Object>();
            var unitProp = iconType?.GetProperty("unit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < _ghostComps.Count; i++)
            {
                var rg = _ghostComps[i];
                if (rg == null) continue;
                string typ = rg.Track?.Type ?? "";
                int slot = 3;
                if (IsAircraft(typ, rg.Track?.Name)) slot = 0;
                else if (typ.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0) slot = 1;
                else if (typ.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0
                    || typ.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0) slot = 2;
                if (slot == 0) air++;
                else if (slot == 1) ship++;
                else if (slot == 2) veh++;
                else bld++;
                bool has = false;
                if (unitProp != null)
                {
                    for (int k = 0; k < icons.Length; k++)
                    {
                        if (icons[k] is not Component icon || !icon.gameObject.activeInHierarchy) continue;
                        var u = unitProp.GetValue(icon) as Component;
                        if (u == null) continue;
                        if (u.gameObject != rg.gameObject && !u.transform.IsChildOf(rg.transform)) continue;
                        has = true;
                        break;
                    }
                }
                if (!has) continue;
                if (slot == 0) airI++;
                else if (slot == 1) shipI++;
                else if (slot == 2) vehI++;
                else bldI++;
            }
            Log.LogInfo("Map icons air=" + airI + "/" + air
                + " ship=" + shipI + "/" + ship
                + " veh=" + vehI + "/" + veh
                + " bld=" + bldI + "/" + bld);
        }

        static void LogOnce(string key, string line, bool warning)
        {
            if (!_logOnce.Add(key)) return;
            if (warning) Log.LogWarning(line);
            else Log.LogInfo(line);
        }

        static object? GetHq(string? coal)
        {
            string want = FactionName(coal);
            if (_hqCache.TryGetValue(want, out var cached)) return cached;
            var hqType = FindGameType("FactionHQ");
            if (hqType == null) return null;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object? scene = null;
            object? asset = null;
            foreach (var o in Resources.FindObjectsOfTypeAll(hqType))
            {
                if (o == null) continue;
                string fac = "";
                try
                {
                    var f = o.GetType().GetField("faction", flags)?.GetValue(o);
                    fac = f?.ToString() ?? "";
                }
                catch { }
                if (o.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0
                    && fac.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (o is Component live && live.gameObject.scene.IsValid())
                {
                    scene = o;
                    break;
                }
                if (asset == null) asset = o;
            }
            object? found = scene ?? asset;
            if (found == null)
            {
                LogOnce("hq:" + want, "no HQ for " + want, true);
                return null;
            }
            _hqCache[want] = found;
            return found;
        }

        static GameObject? TryGameSpawnMissile(ReplayObject obj, UnityEngine.Object? def, Vector3 pos, Quaternion rot)
        {
            if (def == null) return null;
            var st = FindGameType("Spawner");
            if (st == null) return null;
            object? inst = null;
            foreach (var o in Resources.FindObjectsOfTypeAll(st))
                if (o != null) { inst = o; break; }
            if (inst == null) return null;

            var unitType = FindGameType("Unit");
            var prefab = GetDefPrefab(def);
            object? owner = FindLaunchOwner(obj, unitType) ?? FindFactionOwner(obj.Coalition, unitType);
            string coal = owner != null ? "parent" : (obj.Coalition ?? "?");
            Vector3 vel = OrdnanceVelocity(obj);
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            AllowOrdnanceSpawn = true;
            try
            {
                if (owner != null)
                    foreach (var m in st.GetMethods(flags))
                    {
                        if (m.Name != "SpawnMissile") continue;
                        var ps = m.GetParameters();
                        if (ps.Length < 6) continue;
                        object? arg0 = ps[0].ParameterType == typeof(GameObject) ? prefab : def;
                        if (arg0 == null) continue;
                        var anchor = new GameObject("NOReplay_LaunchAt");
                        anchor.transform.SetPositionAndRotation(pos, rot);
                        var args = new object?[ps.Length];
                        args[0] = arg0;
                        args[1] = pos;
                        args[2] = rot;
                        args[3] = vel;
                        args[4] = null;
                        args[5] = owner;
                        for (int i = 0; i < ps.Length; i++)
                        {
                            if (ps[i].ParameterType != typeof(Transform)) continue;
                            args[i] = anchor.transform;
                        }
                        if (RecordConfig.EnableLogging && _launchSig < 2)
                        {
                            _launchSig++;
                            var sig = new System.Text.StringBuilder();
                            for (int i = 0; i < ps.Length; i++)
                            {
                                if (i > 0) sig.Append(',');
                                sig.Append(ps[i].Name).Append(':').Append(ps[i].ParameterType.Name);
                            }
                            Log.LogInfo("SpawnMissile sig " + sig);
                        }
                        var ret = m.Invoke(inst, args);
                        GameObject? go = (ret as Component)?.gameObject ?? ret as GameObject;
                        if (go != null)
                        {
                            go.transform.SetPositionAndRotation(pos, rot);
                            ShowMissile(go);
                            if (!SpawnRush)
                                RetargetStrayLaunchFx(pos, rot);
                            var ownerComp = owner as Component;
                            float dist = ownerComp != null ? Vector3.Distance(ownerComp.transform.position, pos) : -1f;
                            Log.LogDebug("GameSpawn SpawnMissile " + obj.Name + " coal=" + coal
                                + " owner=" + (ownerComp != null ? ownerComp.name : "?")
                                + " dist=" + dist.ToString("0"));
                            if (anchor.transform.childCount == 0)
                                UnityEngine.Object.Destroy(anchor, 8f);
                            return go;
                        }
                        UnityEngine.Object.Destroy(anchor);
                    }
            }
            catch (Exception ex)
            {
                Log.LogWarning("SpawnMissile " + obj.Name + ": " + (ex.InnerException ?? ex).Message);
            }
            finally
            {
                AllowOrdnanceSpawn = false;
            }
            return null;
        }

        static int RetargetStrayLaunchFx(Vector3 pos, Quaternion rot)
        {
            var cam = Camera.main;
            if (cam == null || _ghosts.Count == 0) return 0;
            var pt = Type.GetType("UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule")
                     ?? FindGameType("ParticleSystem");
            if (pt == null) return 0;
            var stop = pt.GetMethod("Stop", new[] { typeof(bool) });
            var clear = pt.GetMethod("Clear", Type.EmptyTypes);
            var play = pt.GetMethod("Play", new[] { typeof(bool) });
            int n = 0;
            Vector3 camPos = cam.transform.position;
            for (int g = 0; g < _ghosts.Count; g++)
            {
                var host = _ghosts[g];
                if (host == null) continue;
                var raw = host.GetComponentsInChildren(pt, true);
                for (int i = 0; i < raw.Length; i++)
                {
                    if (raw[i] is not Component c) continue;
                    if (!LaunchFx.LaunchName(c.gameObject.name) && !LaunchFx.LaunchName(c.transform.parent != null ? c.transform.parent.name : ""))
                        continue;
                    float camDist = Vector3.Distance(c.transform.position, camPos);
                    float launchDist = Vector3.Distance(c.transform.position, pos);
                    if (!LaunchFx.Stray(camDist, launchDist)) continue;
                    try
                    {
                        stop?.Invoke(raw[i], new object[] { true });
                        clear?.Invoke(raw[i], null);
                    }
                    catch { }
                    GameObject copy;
                    try { copy = UnityEngine.Object.Instantiate(c.gameObject, pos, rot); }
                    catch { continue; }
                    copy.name = "NOReplay_LaunchFx";
                    foreach (var ps in copy.GetComponentsInChildren(pt, true))
                    {
                        try { play?.Invoke(ps, new object[] { true }); } catch { }
                    }
                    UnityEngine.Object.Destroy(copy, 8f);
                    n++;
                    if (n >= 4) break;
                }
                if (n >= 4) break;
            }
            if (n > 0)
                Log.LogDebug("Launch fx off camera n=" + n + " at=" + pos.ToString("0"));
            return n;
        }

        static GameObject? SpawnSavedMissile(ReplayObject obj, UnityEngine.Object? def, Vector3 pos, Quaternion rot, Vector3 vel)
        {
            var prefab = GetDefPrefab(def);
            if (prefab == null) return null;
            var st = FindGameType("Spawner");
            object? spawner = null;
            if (st != null)
            {
                foreach (var o in Resources.FindObjectsOfTypeAll(st))
                    if (o != null) { spawner = o; break; }
            }
            var go = UnityEngine.Object.Instantiate(prefab, pos, rot);
            var missile = go.GetComponent(FindGameType("Missile") ?? typeof(Component));
            if (missile != null)
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                void set(string n, object? v)
                {
                    var p = missile.GetType().GetProperty(n, flags);
                    if (p != null && v != null) try { p.SetValue(missile, v); } catch { }
                }
                set("NetworkunitName", obj.Name ?? "");
                set("NetworkstartRotation", rot);
                set("NetworkstartingVelocity", vel);
                var hq = GetHq(obj.Coalition);
                if (hq != null) set("NetworkHQ", hq);
                else LogOnce("hq-unit:" + (obj.Name ?? "") + ":" + (obj.Coalition ?? "-"), "no HQ for " + obj.Name + " coal=" + (obj.Coalition ?? "-"), true);
            }
            var rb = go.GetComponent<Rigidbody>();
            if (rb != null) rb.velocity = vel;
            if (spawner != null)
            {
                var som = spawner.GetType().GetProperty("ServerObjectManager",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? spawner.GetType().BaseType?.GetProperty("ServerObjectManager",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var mgr = som?.GetValue(spawner);
                var spawn = mgr?.GetType().GetMethod("Spawn", new[] { typeof(GameObject) });
                if (spawn != null)
                {
                    try
                    {
                        spawn.Invoke(mgr, new object[] { go });
                        ShowMissile(go);
                        Log.LogInfo("SOM.Spawn " + obj.Name);
                        return go;
                    }
                    catch (Exception ex)
                    {
                        Log.LogWarning("SOM.Spawn " + obj.Name + ": " + (ex.InnerException ?? ex).Message);
                    }
                }
            }
            Log.LogWarning("Missile ohne SOM.Spawn " + obj.Name);
            ShowMissile(go);
            return go;
        }


        static object? FindLaunchOwner(ReplayObject obj, Type? unitType)
        {
            if (unitType == null || string.IsNullOrEmpty(obj.ParentId) || CurrentDoc == null)
                return null;
            ReplayObject? parent = null;
            foreach (var o in CurrentDoc.Objects)
                if (o.Id == obj.ParentId) { parent = o; break; }
            if (parent == null) return null;
            for (int i = 0; i < _ghosts.Count; i++)
            {
                var go = _ghosts[i];
                if (go == null) continue;
                var rg = go.GetComponent<ReplayGhost>();
                if (rg == null || rg.Track == null || rg.Track.Id != parent.Id) continue;
                var u = go.GetComponent(unitType) ?? go.GetComponentInChildren(unitType);
                if (u != null) return u;
            }
            return null;
        }

        static object? FindFactionOwner(string? coal, Type? unitType)
        {
            if (unitType == null) return null;
            string want = FactionName(coal);
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (int i = 0; i < _ghosts.Count; i++)
            {
                var go = _ghosts[i];
                if (go == null) continue;
                var rg = go.GetComponent<ReplayGhost>();
                if (rg != null && IsOrdnance(rg.Track?.Type, rg.Track?.Name)) continue;
                if (rg?.Track != null && FactionName(rg.Track.Coalition) != want) continue;
                var u = go.GetComponent(unitType) ?? go.GetComponentInChildren(unitType);
                if (u == null) continue;
                var hq = unitType.GetProperty("NetworkHQ", flags)?.GetValue(u);
                if (hq == null) continue;
                string fac = hq.GetType().GetField("faction", flags)?.GetValue(hq)?.ToString() ?? hq.ToString();
                if (fac.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) return u;
            }
            return null;
        }

        static object? FindDummyOwner(Type? unitType)
        {
            if (unitType == null) return null;
            for (int i = 0; i < _ghosts.Count; i++)
            {
                var go = _ghosts[i];
                if (go == null) continue;
                var rg = go.GetComponent<ReplayGhost>();
                if (rg != null && IsOrdnance(rg.Track?.Type, rg.Track?.Name)) continue;
                var u = go.GetComponent(unitType) ?? go.GetComponentInChildren(unitType);
                if (u != null) return u;
            }
            foreach (var o in Resources.FindObjectsOfTypeAll(unitType))
            {
                var c = o as Component;
                if (c == null || !c.gameObject.scene.IsValid()) continue;
                var rg = c.GetComponent<ReplayGhost>();
                if (rg != null && IsOrdnance(rg.Track?.Type, rg.Track?.Name)) continue;
                return c;
            }
            return null;
        }

        static Vector3 OrdnanceVelocity(ReplayObject obj)
        {
            if (obj.Samples.Count < 2) return Vector3.zero;
            var a = obj.Samples[0];
            var b = obj.Samples[Math.Min(1, obj.Samples.Count - 1)];
            float dt = b.Time - a.Time;
            if (dt < 0.01f) dt = 0.05f;
            var p0 = GlobalToLocal(a.X, a.Y, a.Z);
            var p1 = GlobalToLocal(b.X, b.Y, b.Z);
            return (p1 - p0) / dt;
        }

        static GameObject? TryGameSpawn(ReplayObject obj, UnityEngine.Object? def, Vector3 pos, Quaternion rot)
        {
            if (_gameSpawnDead || def == null) return null;
            try
            {
                return TryGameSpawnCore(obj, def, pos, rot);
            }
            catch (Exception ex)
            {
                _gameSpawnDead = true;
                Log.LogWarning("GameSpawn aborted: " + ex.Message);
                if (ex.InnerException != null)
                    Log.LogWarning("inner: " + ex.InnerException);
                return null;
            }
        }

        static GameObject? TryGameSpawnCore(ReplayObject obj, UnityEngine.Object? def, Vector3 pos, Quaternion rot)
        {
            var st = FindGameType("Spawner");
            if (st == null) return null;
            object? inst = null;
            foreach (var o in Resources.FindObjectsOfTypeAll(st))
                if (o != null) { inst = o; break; }
            if (inst == null) return null;

            GameObject? prefab = GetDefPrefab(def);
            if (prefab == null) return null;
            object? gp = MakeGlobalPos(obj);
            object? hq = GetHq(obj.Coalition);
            object? livery = MakeLivery();
            object? player = null;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            string t = obj.Type ?? "";
            string want;
            if (IsAircraft(t, obj.Name)) want = "SpawnAircraft";
            else if (IsScenery(t, obj.Name)) want = "SpawnScenery";
            else if (IsBuilding(t, obj.Name)) want = "SpawnBuilding";
            else if (t.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                  || t.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0) want = "SpawnShip";
            else want = "SpawnVehicle";
            float skill = want == "SpawnShip" ? 0.7f : 1f;

            foreach (var m in st.GetMethods(flags))
            {
                if (m.Name != want) continue;
                var ps = m.GetParameters();
                object?[] args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    var p = ps[i];
                    string pn = p.Name ?? "";
                    string pt = p.ParameterType.Name;
                    if (p.ParameterType == typeof(GameObject)) args[i] = prefab;
                    else if (pt == "GlobalPosition") args[i] = gp;
                    else if (p.ParameterType == typeof(Quaternion)) args[i] = rot;
                    else if (p.ParameterType == typeof(Vector3)) args[i] = Vector3.zero;
                    else if (pt == "FactionHQ") args[i] = hq;
                    else if (pt == "Loadout") args[i] = null;
                    else if (pt == "LiveryKey") args[i] = livery;
                    else if (pt == "Player" || pt == "INetworkPlayer") args[i] = player;
                    else if (pt == "Hangar") args[i] = null;
                    else if (p.ParameterType == typeof(string)) args[i] = obj.Name ?? obj.Id;
                    else if (p.ParameterType == typeof(float))
                    {
                        if (pn.IndexOf("fuel", StringComparison.OrdinalIgnoreCase) >= 0) args[i] = 1f;
                        else if (pn.IndexOf("skill", StringComparison.OrdinalIgnoreCase) >= 0) args[i] = skill;
                        else if (pn.IndexOf("brave", StringComparison.OrdinalIgnoreCase) >= 0) args[i] = skill;
                        else args[i] = skill;
                    }
                    else if (p.ParameterType == typeof(bool))
                        args[i] = false;
                    else if (p.HasDefaultValue) args[i] = p.DefaultValue;
                    else args[i] = null;
                }
                try
                {
                    var ret = m.Invoke(inst, args);
                    if (!_spawnLogged || _ghosts.Count < 4)
                    {
                        _spawnLogged = true;
                        Log.LogInfo("GameSpawn " + want + " " + obj.Name + " player=" + (player ?? "null") + " -> " + (ret ?? "null"));
                    }
                    if (ret is GameObject g) return g;
                    if (ret is Component c) return c.gameObject;
                    if (ret != null)
                    {
                        var rt = ret.GetType();
                        if (rt.IsGenericType && rt.Name.StartsWith("ValueTuple"))
                        {
                            var item1 = rt.GetField("Item1")?.GetValue(ret);
                            if (item1 is GameObject g2) return g2;
                            if (item1 is Component c2) return c2.gameObject;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _gameSpawnDead = true;
                    if (!_spawnLogged)
                    {
                        _spawnLogged = true;
                        Log.LogWarning(want + " " + obj.Name + ": " + ex.Message);
                        if (ex.InnerException != null)
                            Log.LogWarning("inner: " + ex.InnerException);
                        Log.LogWarning("GameSpawn tot — nur noch ein Instantiate pro Unit.");
                    }
                    return null;
                }
            }
            return null;
        }

        static GameObject? SpawnCubeFallback(ReplayObject obj)
        {
            if (obj.Samples.Count == 0) return null;
            ReplaySample s;
            if (!obj.TrySample(Clock.Time, out s))
                s = obj.Samples[0];
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "NOReplay_" + (obj.Name ?? obj.Id);
            bool ship = (obj.Type ?? "").IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0;
            go.transform.localScale = ship ? new Vector3(40f, 8f, 80f) : new Vector3(8f, 4f, 12f);
            go.transform.position = GlobalToLocal(s.X, s.Y, s.Z);
            go.transform.rotation = Quaternion.Euler(-s.Pitch, s.Yaw, -s.Roll);
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var rg = go.AddComponent<ReplayGhost>();
            rg.Track = obj;
            return go;
        }

        static Component? FindUnitOn(GameObject go)
        {
            string[] names = { "Aircraft", "Ship", "Vehicle", "GroundUnit", "Unit" };
            foreach (var n in names)
            {
                var t = FindGameType(n);
                if (t == null) continue;
                var c = go.GetComponent(t) ?? go.GetComponentInChildren(t, true);
                if (c != null) return c;
            }
            return null;
        }

        static void ForceReplayView()
        {
            GameObject? target = null;
            foreach (var g in _ghosts)
            {
                if (g == null) continue;
                var gh = g.GetComponent<ReplayGhost>();
                if (gh != null && gh.Track != null && IsAircraft(gh.Track.Type, gh.Track.Name))
                { target = g; break; }
            }
            if (target == null)
            {
                foreach (var g in _ghosts)
                    if (g != null) { target = g; break; }
            }
            if (target != null) TryFollowGhost(target);
            Log.LogInfo("Replay view: orbit on " + (target != null ? target.name : "no target"));
        }

        internal static string? PlayerNameFromCallSign(string? callSign)
        {
            if (string.IsNullOrEmpty(callSign)) return null;
            int a = callSign.IndexOf('(');
            int b = callSign.LastIndexOf(')');
            if (a < 0 || b <= a) return null;
            string inner = callSign.Substring(a + 1, b - a - 1).Trim();
            return inner.Length == 0 ? null : inner;
        }



        static void PinStateText(object host)
        {
            if (StateTextId != 0) return;
            var root = host as Component;
            Component? value = root != null ? FindStateValue(root.transform) : null;
            if (value == null)
            {
                foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
                {
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    value = FindStateValue(t);
                    if (value != null) break;
                }
            }
            if (value == null) return;
            StateTextId = value.GetInstanceID();
            value.GetType().GetProperty("text")?.SetValue(value, "Replay");
            Log.LogInfo("State-Text gepinnt: " + value.gameObject.name);
        }

        static Component? FindStateValue(Transform root)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                string tn = c.GetType().Name;
                if (tn != "Text" && tn != "TextMeshProUGUI" && tn != "TMP_Text") continue;
                var p = c.GetType().GetProperty("text");
                if (p?.GetValue(c) is not string s) continue;
                if (!s.Trim().Equals("State", StringComparison.OrdinalIgnoreCase)) continue;
                var parent = c.transform.parent;
                if (parent == null) continue;
                foreach (var sib in parent.GetComponentsInChildren<Component>(true))
                {
                    if (sib == null || sib == c) continue;
                    string sn = sib.GetType().Name;
                    if (sn != "Text" && sn != "TextMeshProUGUI" && sn != "TMP_Text") continue;
                    if (p.GetValue(sib) is string other && other.Trim().Equals("State", StringComparison.OrdinalIgnoreCase))
                        continue;
                    return sib;
                }
            }
            return null;
        }

        static void SetTextField(object host, string field, string value)
        {
            var f = host.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var tmp = f?.GetValue(host);
            tmp?.GetType().GetProperty("text")?.SetValue(tmp, value);
        }

        static string FormatLoadout(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var parts = new List<string>();
            foreach (var part in raw.Split('|'))
            {
                var bits = part.Split(':');
                if (bits.Length < 2 || string.IsNullOrEmpty(bits[1])) continue;
                string name = bits[1].Replace('_', ' ');
                string count = bits.Length > 2 ? bits[2] : "";
                parts.Add(count.Length > 0 ? name + " x" + count : name);
            }
            return string.Join(", ", parts);
        }

        static void RefreshSpectatorName(object unit, string player)
        {
            var dbg = FindGameType("UnitDebug");
            if (dbg == null) return;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var fFollow = dbg.GetField("followingUnit", flags);
            var fText = dbg.GetField("unitName", flags);
            if (fFollow == null || fText == null) return;
            foreach (var o in Resources.FindObjectsOfTypeAll(dbg))
            {
                if (o == null) continue;
                if (!ReferenceEquals(fFollow.GetValue(o), unit)) continue;
                var tmp = fText.GetValue(o);
                tmp?.GetType().GetProperty("text")?.SetValue(tmp, player);
            }
        }

        static UnityEngine.Object[] _iconCache = Array.Empty<UnityEngine.Object>();
        static float _iconCacheAt = -10f;
        static PropertyInfo? _iconUnitProp;


        static void DetachCamerasFrom(GameObject go)
        {
            if (go == null) return;
            var camType = Type.GetType("UnityEngine.Camera, UnityEngine") ?? FindGameType("Camera");
            if (camType == null) return;
            foreach (var c in go.GetComponentsInChildren(camType, true))
            {
                var t = (c as Component)?.transform;
                if (t == null || t == go.transform) continue;
                t.SetParent(null, true);
            }
            var main = Camera.main;
            if (main != null && (main.transform.IsChildOf(go.transform) || main.transform.parent == go.transform))
                main.transform.SetParent(null, true);
        }




        static void TryRegisterGhostOnMap(GameObject go, bool followCam = true)
        {
            if (go == null) return;
            var unit = FindUnitOn(go);
            if (unit == null)
            {
                if (_ghosts.Count <= 8)
                    Log.LogWarning("No Unit component on " + go.name);
                return;
            }
            var unitType = unit.GetType();
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var track = go.GetComponent<ReplayGhost>()?.Track;
            ApplyReplayIdentity(go, track);
            object? hq = GetHq(track?.Coalition);
            if (hq != null)
                try { unitType.GetProperty("NetworkHQ", flags)?.SetValue(unit, hq); } catch { }
            if (followCam)
            {
                try { unitType.GetMethod("InitializeUnit", flags)?.Invoke(unit, null); } catch { }
            }
            try
            {
                var reg = unitType.GetMethod("RegisterUnit", flags);
                if (reg != null)
                {
                    var ps = reg.GetParameters();
                    object?[] args = ps.Length == 0 ? Array.Empty<object>() : new object?[] { null };
                    reg.Invoke(unit, args);
                }
            }
            catch { }
            var mapType = FindGameType("DynamicMap");
            if (mapType != null)
            {
                UnityEngine.Object? map = null;
                foreach (var o in Resources.FindObjectsOfTypeAll(mapType))
                    if (o != null) { map = o; break; }
                if (map != null)
                {
                    try { mapType.GetMethod("SpawnIconForUnit", flags)?.Invoke(map, new object[] { unit }); } catch { }
                    try { mapType.GetMethod("GetOrAddIcon", flags)?.Invoke(map, new object[] { unit }); } catch { }
                }
            }
        }

        static System.Collections.IEnumerator SimpleLiveryFix(GameObject go)
        {
            yield return new WaitForSeconds(4f);
            if (go == null) yield break;
            var rg = go.GetComponent<ReplayGhost>();
            if (rg == null) yield break;
            rg.PaintMissingLivery();
            if (RecordConfig.EnableLogging)
                Log.LogInfo("Livery-SimpleFix " + go.name);
        }

        static Texture? FindLiveryTexture(GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                var mats = rends[i]?.sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat != null && mat.HasProperty("_Livery"))
                    {
                        var t = mat.GetTexture("_Livery");
                        if (t != null) return t;
                    }
                }
            }
            return null;
        }

        static void SpreadLiveryTexture(GameObject go, Texture src)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            int fixedCount = 0;
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null) continue;
                var mats = r.materials;
                if (mats == null) continue;
                bool dirty = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null) continue;
                    string sh = mat.shader != null ? mat.shader.name : "";
                    bool skin = sh.IndexOf("AircraftSkin", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool lit = sh.IndexOf("Universal Render Pipeline/Lit", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!skin && !lit) continue;
                    if (skin && mat.HasProperty("_Livery"))
                    {
                        mat.SetTexture("_Livery", src);
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.3f);
                        dirty = true;
                        fixedCount++;
                    }
                    else if (lit && mat.HasProperty("_BaseMap"))
                    {
                        mat.SetTexture("_BaseMap", src);
                        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.3f);
                        dirty = true;
                        fixedCount++;
                    }
                }
                if (dirty) r.materials = mats;
            }
            if (fixedCount > 0)
                Log.LogInfo("Livery-Spread " + fixedCount + " mats on " + go.name);
        }

    }
}