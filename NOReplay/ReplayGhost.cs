using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NOReplay
{
    [DefaultExecutionOrder(-200)]
    public partial class ReplayGhost : MonoBehaviour
    {
        public ReplayObject? Track;

        static Type? _shaftType;
        static Type? _propType;
        static Type? _cspType;
        static Type? _fanType;
        static Type? _tfanType;
        static Type? _tjetType;
        static Type? _acType;
        static Type? _engType;
        static FieldInfo? _fAcEngines;
        static FieldInfo? _fAcEngineStates;
        static FieldInfo? _fTjetSrc;
        static FieldInfo? _fTjetRpm;
        static FieldInfo? _fTjetMax;
        static Type? _gearType;
        static FieldInfo? _fRotorSrc;
        static FieldInfo? _fRotorExt;
        static FieldInfo? _fRotorHub;
        static FieldInfo? _fRotorDir;
        static FieldInfo? _fRotorUnfold;
        static FieldInfo? _fTfanSrc;
        static FieldInfo? _fTfanRpm;
        static FieldInfo? _fTfanMax;
        static FieldInfo? _fFanSrc;
        static FieldInfo? _fPfanSrc;
        static FieldInfo? _fCspRpm;
        static FieldInfo? _fCspHub;
        static FieldInfo? _fCspDir;
        static FieldInfo? _fCspAudio;
        static FieldInfo? _fCspVol;
        static FieldInfo? _fCspPitch;
        static FieldInfo? _fFanRpm;
        static FieldInfo? _fGearDoors;
        static FieldInfo? _fRadarAlt;
        static FieldInfo? _fGearHinge;
        static FieldInfo? _fHingeBase;
        static FieldInfo? _fFoldDeg;
        static FieldInfo? _fHingePos;
        static FieldInfo? _fHingeMotion;
        static FieldInfo? _fStrut;
        static FieldInfo? _fStrutRot;
        static FieldInfo? _fAngSpeed;
        static FieldInfo? _fAngPos;
        static FieldInfo? _fNomRpm;
        static FieldInfo? _fStartup;
        static MethodInfo? _mAnimate;
        static FieldInfo? _fThrottle;
        static FieldInfo? _fRpm;
        static FieldInfo? _fStarted;
        static FieldInfo? _fOperable;
        static FieldInfo? _fHasFuel;
        static FieldInfo? _fIgnition;
        static FieldInfo? _fEngMaxPublic;
        static FieldInfo? _fCspExt;
        static Type? _nozzleType;
        static MethodInfo? _mThrust;
        static FieldInfo? _fHeatHaze;
        static FieldInfo? _fAfterburners;
        static MethodInfo? _mSetFlightAssist;
        static MethodInfo? _mGetControlsFilter;
        static Type?[]? _assistTypes;
        static bool _assistTypesBound;
        static bool _getInputsLooked;
        static bool _inputFieldsLooked;
        static FieldInfo? _fInThrottle;
        static FieldInfo? _fInBrake;
        static FieldInfo? _fFold;
        static MethodInfo? _mSetGear;
        static MethodInfo? _mMoveGear;
        static MethodInfo? _mUpdateParts;
        static bool _bound;
        static bool _dumpedKids;

        Renderer[] _rend = Array.Empty<Renderer>();
        readonly HashSet<Renderer> _knownRends = new();
        readonly HashSet<Renderer> _disabledInPrefab = new();
        readonly Dictionary<int, string> _rendTouch = new();
        bool _liveryPainted;
        Component[] _shafts = Array.Empty<Component>();
        Component[] _props = Array.Empty<Component>();
        Component[] _engs = Array.Empty<Component>();
        Component[] _tfans = Array.Empty<Component>();
        Component[] _engineList = Array.Empty<Component>();
        bool _engineListReady;
        Component[] _nozzles = Array.Empty<Component>();
        bool _nozzlesBound;
        bool _ignitionBound;
        Component[] _ignitionTargets = Array.Empty<Component>();
        bool _throttleBound;
        bool _throttleGiveUp;
        Component? _throttleAc;
        readonly object[] _thrustArgs = new object[5];
        readonly object[] _particleArgs = new object[3];
        struct SpeedWrite
        {
            public object Target;
            public Action<object, float> Set;
        }
        SpeedWrite[] _speeds = Array.Empty<SpeedWrite>();
        Component[] _unitComps = Array.Empty<Component>();
        Component? _aircraftComp;
        float _nextRadarAltAt;
        Rigidbody[] _motionRbs = Array.Empty<Rigidbody>();
        bool _motionBound;
        bool _surfDone;
        Component[] _gears = Array.Empty<Component>();
        Component[] _shipProps = Array.Empty<Component>();
        Component? _shipUnit;
        object? _vehIdle;
        object? _vehDrive;
        static FieldInfo? _fPropRpm;
        static FieldInfo? _fPropRatio;
        static FieldInfo? _fPropNom;
        float _spawnY = float.NaN;
        bool _cspAudioOn;
        bool _gearLockedUp;
        bool? _gearDownSent;
        bool _haveGearAcmi;
        bool _gearFromAcmi;
        Light[] _landLights = Array.Empty<Light>();
        Renderer[] _navRends = Array.Empty<Renderer>();
        bool _landLightsBound;
        float _prevX, _prevY, _prevZ, _prevT = -1f;
        Vector3 _prevLocalPos;
        float _spdMs;
        Vector3 _velMs;
        bool _visible = true;
        bool _asleep;
        float _fold;
        float _doorAmt = 1f;
        bool _air;
        LineRenderer? _trail;
        bool _ship;
        bool _ordnance;
        internal bool IsOrdnancePublic => _ordnance;
        internal bool IsFlare => IsFlareTrack();
        bool _neutral;
        bool _haveThr;
        float _thr;
        bool _brakeClosed;
        readonly List<Transform> _brakeTr = new();
        readonly List<Quaternion> _brakeRest = new();
        bool _boomed;
        int _blastsPlayed;
        float[] _blastTimes = Array.Empty<float>();
        ReplayObject? _blastTrack;
        float[] _fireTimes = Array.Empty<float>();
        ReplayObject? _fireTrack;
        bool _cookFireOn;
        readonly List<CookFlame> _cookFire = new List<CookFlame>();
        bool _cookFirePaused;
        bool _fireCulled;
        bool _fireCullLogged;
        float _fireSimClock = -1f;
        float _fireSimSpeed = -999f;
        internal bool IsWrecked => _boomed;
        bool _ordAudioOn;
        bool _ordVoiceHeld;
        Component[] _ordFx = Array.Empty<Component>();
        static GameObject? _boomPrefab;
        static bool _boomTried;
        Rigidbody[] _rbs = Array.Empty<Rigidbody>();
        bool[] _rbSkip = Array.Empty<bool>();
        Vector3 _velApplied;
        bool _velAppliedSet;
        Collider[] _cols = Array.Empty<Collider>();
        Transform[] _parts = Array.Empty<Transform>();
        Vector3[] _partPos = Array.Empty<Vector3>();
        Quaternion[] _partRot = Array.Empty<Quaternion>();
        Transform[] _partPar = Array.Empty<Transform>();
        bool[] _partSkip = Array.Empty<bool>();
        Vector3 _lastP;
        bool _haveLast;
        internal Transform Drive => _drive != null ? _drive : transform;
        Transform _drive;
        int _lastKids = -1;

        const float AirVis = 80000f;
        const float GroundVis = 2500f;
        bool _colsOff;
        Renderer[]? _flareRends;
        int _flareKids = -1;
        public static readonly System.Collections.Generic.Dictionary<int, Vector3> Velocities = new System.Collections.Generic.Dictionary<int, Vector3>();
        static readonly System.Collections.Generic.HashSet<string> _pylonLogged = new System.Collections.Generic.HashSet<string>();

        void RefreshRenderers()
        {
            var all = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                if (r == null) continue;
                if (_knownRends.Add(r) && !r.enabled && !RendererForcedOff(r))
                {
                    _disabledInPrefab.Add(r);
                    TouchRend(r, "RefreshRenderers");
                }
            }
            _rend = all;
            SyncHardpointRenderers();
            ReapplyReplayHides();
            ProtectPropulsionParts();
        }

        void SyncHardpointRenderers()
        {
            var wmT = Plugin.FindGameType("WeaponManager");
            if (wmT == null) return;
            var wm = GetComponent(wmT) ?? GetComponentInChildren(wmT, true);
            if (wm == null) return;
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var sets = wmT.GetField("hardpointSets", flags)?.GetValue(wm) as Array;
            if (sets == null) return;

            FieldInfo? fSetMount = null;
            FieldInfo? fHardpoints = null;
            FieldInfo? fHpMount = null;
            FieldInfo? fPlug = null;
            FieldInfo? fPylonOpts = null;
            MethodInfo? mShowPylon = null;
            FieldInfo? fPylonRend = null;

            for (int i = 0; i < sets.Length; i++)
            {
                var set = sets.GetValue(i);
                if (set == null) continue;
                var st = set.GetType();
                fSetMount ??= st.GetField("weaponMount", flags);
                fHardpoints ??= st.GetField("hardpoints", flags);

                var setMount = fSetMount?.GetValue(set) as UnityEngine.Object;
                if (fHardpoints?.GetValue(set) is not System.Collections.IList hps) continue;

                for (int j = 0; j < hps.Count; j++)
                {
                    var hp = hps[j];
                    if (hp == null) continue;
                    var ht = hp.GetType();
                    fHpMount ??= ht.GetField("mount", flags);
                    fPlug ??= ht.GetField("Plug", flags);
                    fPylonOpts ??= ht.GetField("pylonOptions", flags);
                    mShowPylon ??= ht.GetMethod("ShowPylon", flags);

                    var hpMount = fHpMount?.GetValue(hp) as UnityEngine.Object;
                    if (setMount != null && hpMount == null)
                    {
                        try { fHpMount?.SetValue(hp, setMount); } catch { }
                        hpMount = setMount;
                    }

                    bool loaded = setMount != null || hpMount != null;
                    var watched = new List<Renderer>();
                    var beforeOn = new List<bool>();
                    void Watch(Renderer? r)
                    {
                        if (r == null) return;
                        watched.Add(r);
                        beforeOn.Add(r.enabled);
                    }
                    Watch(fPlug?.GetValue(hp) as Renderer);
                    Array? optList = fPylonOpts?.GetValue(hp) as Array;
                    if (optList != null)
                    {
                        for (int k = 0; k < optList.Length; k++)
                        {
                            var opt = optList.GetValue(k);
                            if (opt == null) continue;
                            fPylonRend ??= opt.GetType().GetField("renderer", flags);
                            Watch(fPylonRend?.GetValue(opt) as Renderer);
                        }
                    }
                    try { mShowPylon?.Invoke(hp, new object[] { loaded }); } catch { }

                    var note = new System.Text.StringBuilder();
                    note.Append("Pylon ").Append(name).Append(" hp=").Append(j)
                        .Append(" loaded=").Append(loaded ? 1 : 0);
                    for (int w = 0; w < watched.Count; w++)
                    {
                        var r = watched[w];
                        if (r == null) continue;
                        bool was = beforeOn[w];
                        bool now = r.enabled;
                        note.Append(' ').Append(r.name).Append(':')
                            .Append(was ? 1 : 0).Append("->").Append(now ? 1 : 0);
                        // ShowPylon(false) turns every pylon renderer off. The
                        // three-build test showed that set includes the laser
                        // turret mesh. Plug stays as ShowPylon left it, which
                        // is what keeps the HLT-HEL body on.
                        if (!now && LaserMountRenderer(r))
                        {
                            r.enabled = true;
                            note.Append(" restore:1");
                        }
                    }
                    if (_pylonLogged.Add(name + "|" + j))
                        Plugin.Log?.LogDebug(note.ToString());

                    if (fPlug?.GetValue(hp) is Renderer plug && plug != null)
                        ApplyHardpointRendererState(plug, plug.enabled);

                    if (optList != null)
                    {
                        for (int k = 0; k < optList.Length; k++)
                        {
                            var opt = optList.GetValue(k);
                            if (opt == null) continue;
                            fPylonRend ??= opt.GetType().GetField("renderer", flags);
                            if (fPylonRend?.GetValue(opt) is Renderer pr && pr != null)
                                ApplyHardpointRendererState(pr, pr.enabled);
                        }
                    }
                }
            }

            // On UH-90 Ibis (UtilityHelo1), the rear side doorway is split into:
            //   - windowCover_L / windowCover_R (upper half with two small windows, enabled in raw prefab)
            //   - slidingDoor_L / slidingDoor_R (sliding door panel including the lower half, disabled in raw prefab)
            // Ensure slidingDoor_L/R is enabled alongside windowCover_L/R (or when front door_FL/FR is open)
            // so the lower half of the rear side door is never missing.
            Renderer? doorFL = null, doorFR = null;
            Renderer? winL = null, winR = null;
            Renderer? slideL = null, slideR = null;
            for (int i = 0; i < _rend.Length; i++)
            {
                var r = _rend[i];
                if (r == null) continue;
                switch (r.name)
                {
                    case "door_FL": doorFL = r; break;
                    case "door_FR": doorFR = r; break;
                    case "windowCover_L": winL = r; break;
                    case "windowCover_R": winR = r; break;
                    case "slidingDoor_L": slideL = r; break;
                    case "slidingDoor_R": slideR = r; break;
                }
            }
            if (slideL != null)
            {
                bool showL = (winL != null && !_disabledInPrefab.Contains(winL))
                          || (doorFL != null && _disabledInPrefab.Contains(doorFL));
                if (showL) ApplyHardpointRendererState(slideL, true);
            }
            if (slideR != null)
            {
                bool showR = (winR != null && !_disabledInPrefab.Contains(winR))
                          || (doorFR != null && _disabledInPrefab.Contains(doorFR));
                if (showR) ApplyHardpointRendererState(slideR, true);
            }
        }

        // Hardpoint.ShowPylon(false) disables every HardpointPylon.renderer and
        // enables Plug. The three-build test showed those pylon renderers are
        // the laser turret meshes, and Plug is what keeps the HLT-HEL body on.
        // Only the renderer on the turret or on the Laser object is put back.
        // beamRenderer is a child and is not one of those two objects.
        bool LaserMountRenderer(Renderer r)
        {
            if (r == null) return false;
            var host = r.gameObject;
            if (host.GetComponent<Laser>() != null) return true;
            var turret = host.GetComponent<Turret>();
            return turret != null && turret.GetComponentInChildren<Laser>(true) != null;
        }

        void TouchRend(Renderer r, string why)
        {
            if (r == null || string.IsNullOrEmpty(why)) return;
            _rendTouch[r.GetInstanceID()] = why;
        }

        void ApplyHardpointRendererState(Renderer r, bool shouldRender)
        {
            _knownRends.Add(r);
            if (shouldRender)
            {
                _disabledInPrefab.Remove(r);
                r.enabled = _visible;
            }
            else
            {
                _disabledInPrefab.Add(r);
                r.enabled = false;
            }
        }

        internal Vector3 CameraFeedVelocity()
        {
            var clock = Plugin.Clock;
            if (clock == null || clock.Paused) return Vector3.zero;
            return _velMs * clock.Speed;
        }

        bool CheckIsShip(string t, string nm, string gn)
        {
            if (t.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Boat", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Watercraft", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Corvette", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Carrier", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Destroyer", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Frigate", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Cruiser", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Patrol", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Landing", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Barge", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Boat", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Corvette", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Carrier", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Destroyer", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Frigate", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Cruiser", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Patrol", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Landing Craft", StringComparison.OrdinalIgnoreCase) >= 0
                || nm.IndexOf("Barge", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Boat", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Carrier", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Corvette", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Destroyer", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Frigate", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Cruiser", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Patrol", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("LandingCraft", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Barge", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            var tShip = Plugin.FindGameType("Ship");
            if (tShip != null && (GetComponent(tShip) != null || GetComponentInChildren(tShip, true) != null))
                return true;
            return false;
        }

        void DetectKind()
        {
            string t = Track?.Type ?? "";
            string nm = Track?.Name ?? "";
            string gn = gameObject.name ?? "";
            bool parachutist = t.IndexOf("Parachutist", StringComparison.OrdinalIgnoreCase) >= 0;
            _air = !parachutist && (gn.IndexOf("COIN", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Helo", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("VTOL", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("trainer", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Darkreach", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Revoker", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Tarantula", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Ifrit", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Medusa", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Ibis", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Vagrant", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Brawler", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("FixedWing", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("Rotorcraft", StringComparison.OrdinalIgnoreCase) >= 0
                || t.IndexOf("+Air+", StringComparison.OrdinalIgnoreCase) >= 0
                || Plugin.IsAircraftPublic(t, Track?.Name)
                || Plugin.IsAircraftPublic(gn, Track?.Name ?? gn));
            if (!_air)
                _ship = CheckIsShip(t, nm, gn);
            string coal = Track?.Coalition ?? "";
            _neutral = coal.IndexOf("Neutral", StringComparison.OrdinalIgnoreCase) >= 0
                       || coal.IndexOf("Green", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal void Adopt(ReplayObject track)
        {
            Track = track;
            ClearAppliedLoadout();
            DetectKind();
            _ordnance = Plugin.IsOrdnancePublic(track.Type, track.Name);
            if (_ordnance) _ship = false;
            _drive = _ordnance ? transform : FindDrive();
            if (_drive == null) _drive = transform;
            _asleep = false;
            _visible = false;
            if (_ordnance)
            {
                enabled = true;
                transform.SetParent(null, true);
                if (_rend == null || _rend.Length == 0)
                    RefreshRenderers();
                for (int i = 0; i < _rend.Length; i++)
                    if (_rend[i] != null && !_disabledInPrefab.Contains(_rend[i])) _rend[i].enabled = true;
                _visible = true;
            }
        }

        void Awake()
        {
            string n = gameObject.name ?? "";
            _ordnance = Plugin.IsOrdnancePublic(Track?.Type, Track?.Name)
                || Plugin.IsOrdnancePublic(null, n.Replace("NOReplay_", ""));
            RefreshRenderers();
            if (!_ordnance)
            {
                for (int i = 0; i < _rend.Length; i++)
                {
                    if (_rend[i] == null) continue;
                    _rend[i].enabled = false;
                    TouchRend(_rend[i], "Awake");
                }
                _visible = false;
            }
            else
            {
                for (int i = 0; i < _rend.Length; i++)
                    if (_rend[i] != null && !_disabledInPrefab.Contains(_rend[i])) _rend[i].enabled = true;
                _visible = true;
            }
            var cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }
            var rbs = GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++)
            {
                if (rbs[i] == null) continue;
                rbs[i].isKinematic = true;
                rbs[i].detectCollisions = false;
            }
            SnapSurfacesNow();
        }

        void Update()
        {
            long t0 = ReplayPerf.Stamp();
            UpdateMotion();
            ReplayPerf.Add("ghost-update", ReplayPerf.Stamp() - t0);
        }

        void UpdateMotion()
        {
            // A paused clock with no seek has nothing new to write. The frame
            // pause or seek begins still runs, so rotors and audio can stop.
            if (PauseSettled()) return;
            // Runs at DefaultExecutionOrder(-200), after FixedUpdate() and before SlowUpdateRunner / Downwash / DownwashEffect Update().
            if (_air && !_neutral)
            {
                WriteUnitMotion(_spdMs, _velMs);
                DriveDownwashThrust(_visible && !_neutral, _haveThr ? _thr : 0.75f);
                return;
            }
            if (_ship && !_neutral)
            {
                WriteUnitMotion(_spdMs, _velMs);
                return;
            }
            if (!_air && !_ship && !_ordnance) return;
            if (!Plugin.AudioNear(gameObject, 800f) && !_air && !_ship) return;
            WriteUnitMotion(_spdMs, _velMs);
        }

        Component[] _rewindPs = Array.Empty<Component>();
        bool _rewindPsReady;
        static Type? _rewindPsType;
        static System.Reflection.MethodInfo? _rewindStop;
        static System.Reflection.MethodInfo? _rewindClear;

        internal void ClearRewindParticles()
        {
            if (!_rewindPsReady)
            {
                _rewindPsReady = true;
                if (_rewindPsType == null)
                {
                    _rewindPsType = Type.GetType("UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule")
                        ?? Plugin.FindGameType("ParticleSystem");
                    if (_rewindPsType != null)
                    {
                        _rewindStop = _rewindPsType.GetMethod("Stop", Type.EmptyTypes);
                        _rewindClear = _rewindPsType.GetMethod("Clear", new[] { typeof(bool) });
                    }
                }
                if (_rewindPsType == null) return;
                var raw = GetComponentsInChildren(_rewindPsType, true);
                var list = new System.Collections.Generic.List<Component>(raw.Length);
                for (int i = 0; i < raw.Length; i++)
                    if (raw[i] is Component c && c != null) list.Add(c);
                _rewindPs = list.ToArray();
            }
            for (int i = 0; i < _rewindPs.Length; i++)
            {
                var ps = _rewindPs[i];
                if (ps == null) continue;
                try { _rewindStop?.Invoke(ps, null); } catch { }
                try { _rewindClear?.Invoke(ps, new object[] { true }); } catch { }
            }
            ResetFx();
        }

        void OnDisable()
        {
            StopSurfaceFx(false);
            HideCasePattern();
            ClearShipSplash();
        }

        void OnDestroy()
        {
            ReplayPerf.Died(_ordnance ? (IsFlareTrack() ? LifeKind.Flare : LifeKind.Missile) : LifeKind.Unit);
            ReleaseScorches("end");
            ClearStructural();
            ReleaseWheelMaterials();
            DestroyDownwashTransforms();
            ReleaseGunVisuals();
            ReleaseLasers();
            ReleaseChutes();
            if (_trail != null)
            {
                UnityEngine.Object.Destroy(_trail.gameObject);
                _trail = null;
            }
            DestroyCasePattern();
            try
            {
                // Plugin.Log.LogInfo("GO weg " + name + " " + (Track != null ? Track.Name : "?")
                //     + " t=" + Plugin.Clock.Time.ToString("0.0"));
            }
            catch { }
        }

        void Start()
        {
            DetectKind();
            string t = Track?.Type ?? "";
            string nm = Track?.Name ?? "";
            string gn = gameObject.name ?? "";
            _ordnance = Plugin.IsOrdnancePublic(t, Track?.Name);
            _ship = !_ordnance && !_air && CheckIsShip(t, nm, gn);
            _drive = _ordnance ? transform : FindDrive();
            if (_drive == null) _drive = transform;
            if (_ordnance)
            {
                DisableMissileSim();
                CacheFlightClip();
                SetGhostVisible(true);
                return;
            }
            if (_air)
            {
                int rc = _drive.GetComponentsInChildren<Renderer>(true).Length;
                string par = transform.parent != null ? transform.parent.name : "-";
                // Plugin.Log.LogInfo("Ghost-Hier " + gameObject.name
                // + " parent=" + par
                // + " children=" + transform.childCount
                // + " drive=" + _drive.name
                // + " rend=" + rc);
            }
            FreezePhysics();
            SilenceAirframe();
            if (!_ordnance)
            {
                EnsureRadarsCurrent(true);
                EnsureGunsCurrent(true);
            }
            SuppressDamageFx();
            DisableFlightAssist();
            SnapSurfacesNow();
            CaptureSurfaceRest();
            if (!_neutral) NeutralizeSurfaces();
            HideLoadoutBits();
            if (_neutral)
            {
                if (RecordConfig.EnableLogging)
                    Plugin.Log.LogInfo("Neutral-Freeze " + (Track?.Name ?? name)
                        + " coal=" + (Track?.Coalition ?? "-"));
                FreezeNeutral();
            }
            if (_air)
            {
                ForceSimplePhysics();
                CacheLocals();
                PaintMissingLivery();
                Invoke(nameof(Recache), 2f);
                Bind();
                CacheFx();
                DumpFxNames();
            }
            if (_ship)
            {
                Bind();
                CacheShipFx();
                BindMotion();
                TryBindWires();
                TryBindBall();
            }
            if (_air) TryBindHook();
            Plugin.ApplyReplayIdentity(gameObject, Track);
            if (!_air && !_ship && !_ordnance)
            {
                CacheVehicleAudio();
                Plugin.KillLaserBeams(gameObject);
            }
            if (_ordnance) IgniteMissileFx();
            if (!_ordnance)
                MuteAllSources();
            SpatializeSources();
            if (!_neutral) Invoke(nameof(SpatializeSources), 1.5f);
            RefreshRenderers();
            if (!_ordnance)
                SetGhostVisible(false);
            else
                SetGhostVisible(true);
            _lastKids = Drive.childCount;
            if (RecordConfig.EnableLogging && _air && !_dumpedKids)
            {
                _dumpedKids = true;
                var trs = GetComponentsInChildren<Transform>(true);
                var names = new System.Text.StringBuilder("Kids ");
                names.Append(gameObject.name).Append(':');
                for (int i = 0; i < trs.Length && i < 40; i++)
                    names.Append(' ').Append(trs[i].name);
                Plugin.Log.LogInfo(names.ToString());
            }
        }

        internal void SleepFar(Vector3 camPos)
        {
            if (!IsTrackAlive()) return;
            if (_air || _ship || _ordnance) return;
            float lim = GroundVis * GroundVis;
            bool far = (transform.position - camPos).sqrMagnitude > lim;
            if (far)
            {
                if (!_asleep) EnterSleep();
                enabled = false;
            }
            else if (!enabled)
            {
                enabled = true;
            }
        }

        static bool IsIgnored(Transform t)
        {
            while (t != null)
            {
                string n = t.name ?? "";
                if (n.IndexOf("camera", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (n.IndexOf("pivot", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (n.IndexOf("scrape", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                t = t.parent;
            }
            return false;
        }

        static bool IsMapGeo(string n)
        {
            return n.IndexOf("Hangar", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Revet", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Helipad", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Taxi", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Runway", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Building", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Tower", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Pad", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Road", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void Recache()
        {
            if (!_air) return;
            RefreshRenderers();
            ForceSimplePhysics();
            FreezePhysics();
            SilenceAirframe();
            _killPsBound = false;
            SuppressDamageFx();
            DisableFlightAssist();
            CacheFx();
            AdoptOrphanFx();
            EnsureGunsCurrent(true);
            EnsureRadarsCurrent(true);
            CacheLocals();
            PaintMissingLivery();
            // Plugin.Log.LogInfo("Ghost-Recache " + gameObject.name
            // + " drive=" + Drive.name
            // + " kids=" + Drive.childCount
            // + " parts=" + _parts.Length
            // + " shaft=" + _shafts.Length
            // + " prop=" + _props.Length
            // + " gear=" + _gears.Length
            // + " eng=" + _engs.Length);
        }

        void ForceSimplePhysics()
        {
            foreach (var beh in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (beh == null) continue;
                if (beh.GetType().Name != "Aircraft") continue;
                var m = beh.GetType().GetMethod("SetSimplePhysics",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null)
                {
                    try { m.Invoke(beh, null); }
                    catch { }
                    // Plugin.Log.LogInfo("Ghost-Simple " + gameObject.name);
                }
            }
        }

        void FindVisualBuddy()
        {
            var origin = transform.position;
            float max = 8f * 8f;
            Transform best = null;
            int bestR = Drive.GetComponentsInChildren<Renderer>(true).Length;
            var rends = FindObjectsOfType<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null) continue;
                var tr = r.transform;
                if (IsIgnored(tr) || IsMapGeo(tr.name)) continue;
                if ((tr.position - origin).sqrMagnitude > max) continue;
                var g = tr.GetComponentInParent<ReplayGhost>();
                if (g != null && g != this) continue;
                var root = tr;
                while (root.parent != null && root.parent.GetComponent<ReplayGhost>() == null
                    && !IsIgnored(root.parent) && !IsMapGeo(root.parent.name))
                    root = root.parent;
                int rc = root.GetComponentsInChildren<Renderer>(true).Length;
                if (rc > bestR)
                {
                    best = root;
                    bestR = rc;
                }
            }
            if (best != null && best != Drive)
            {
                _drive = best;
                // Plugin.Log.LogInfo("Ghost-Vis " + gameObject.name + " -> " + best.name + " rend=" + bestR);
            }
        }

        void OnTransformChildrenChanged()
        {
            if (!_air) return;
            int n = Drive.childCount;
            if (n == _lastKids) return;
            string extra = "";
            Transform ch = n > 0 ? Drive.GetChild(n - 1) : null;
            if (ch != null) extra = " +" + ch.name;
            // Plugin.Log.LogInfo("Ghost-Kids " + gameObject.name + " " + _lastKids + " -> " + n
            // + extra + " t=" + Plugin.Clock.Time.ToString("0.0"));
            _lastKids = n;
            if (ch != null && IsIgnored(ch)) return;
            RefreshRenderers();
            _liveryPainted = false;
            FreezePhysics();
            HideLoadoutBits();
            InvalidateStructure();
            EnsureGunsCurrent(true);
            EnsureRadarsCurrent(true);
            CacheLocals();
        }

        static bool IsLoadoutProp(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            return n.IndexOf("ladder", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("stair", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("boarding", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("gantry", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("scaffold", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("airstair", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        Transform[] _ladderHide = Array.Empty<Transform>();
        int _ladderRescan;

        static bool IsLoadoutTransform(Transform t)
        {
            if (IsLoadoutProp(t.name)) return true;
            var filter = t.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null && IsLoadoutProp(filter.sharedMesh.name))
                return true;
            var behs = t.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behs.Length; i++)
            {
                var beh = behs[i];
                if (beh != null && IsLoadoutProp(beh.GetType().Name)) return true;
            }
            return false;
        }

        internal static void HideLoadoutProps(GameObject go)
        {
            if (go == null) return;
            var trs = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < trs.Length; i++)
            {
                var t = trs[i];
                if (t == null || t == go.transform) continue;
                if (!IsLoadoutTransform(t)) continue;
                if (t.gameObject.activeSelf) t.gameObject.SetActive(false);
            }
        }

        void HideLoadoutBits()
        {
            var trs = GetComponentsInChildren<Transform>(true);
            var found = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < trs.Length; i++)
            {
                var t = trs[i];
                if (t == null || t == transform) continue;
                if (!IsLoadoutTransform(t)) continue;
                found.Add(t);
                t.gameObject.SetActive(false);
            }
            _ladderHide = found.ToArray();
        }

        void ReapplyLadders()
        {
            for (int i = 0; i < _ladderHide.Length; i++)
            {
                var t = _ladderHide[i];
                if (t != null && t.gameObject.activeSelf)
                    t.gameObject.SetActive(false);
            }
        }

        Transform FindDrive()
        {
            Transform best = transform;
            int bestR = transform.GetComponentsInChildren<Renderer>(true).Length;
            for (var t = transform; t != null; t = t.parent)
            {
                int r = t.GetComponentsInChildren<Renderer>(true).Length;
                if (r >= bestR)
                {
                    best = t;
                    bestR = r;
                }
            }
            if (transform.parent != null)
            {
                var p = transform.parent;
                for (int i = 0; i < p.childCount; i++)
                {
                    var sib = p.GetChild(i);
                    int r = sib.GetComponentsInChildren<Renderer>(true).Length;
                    if (r > bestR)
                    {
                        best = sib;
                        bestR = r;
                    }
                }
            }
            return best;
        }

        // A carrier deck is a ship ghost. Colliders on ghosts are turned off so
        // they do not shove anything; a tyre linecast then misses the deck and
        // the landing is silent. The deck is switched back on. The body stays
        // kinematic and does not detect collisions, so the gear is not a live
        // suspension. Terrain is not a ghost, which is why a runway can still
        // be heard when this deck is absent.
        internal bool HasDeck
        {
            get
            {
                if (!_ship) return false;
                float t = Plugin.Clock != null ? Plugin.Clock.Time : 0f;
                return !ShipIsDead(t);
            }
        }

        internal Collider[] DeckColliders()
        {
            if (_cols == null || _cols.Length == 0)
                _cols = GetComponentsInChildren<Collider>(true);
            return _cols;
        }

        void OpenDeck()
        {
            if (!_ship) return;
            float t = Plugin.Clock != null ? Plugin.Clock.Time : 0f;
            if (ShipIsDead(t)) return;
            if (_cols == null || _cols.Length == 0)
                _cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < _cols.Length; i++)
            {
                var c = _cols[i];
                if (c == null || IsIgnored(c.transform)) continue;
                if (!c.enabled) c.enabled = true;
            }
        }

        void FreezePhysics()
        {
            var root = Drive;
            _rbs = root.GetComponentsInChildren<Rigidbody>(true);
            _rbSkip = new bool[_rbs.Length];
            _velAppliedSet = false;
            for (int i = 0; i < _rbs.Length; i++)
            {
                var rb = _rbs[i];
                _rbSkip[i] = rb == null || IsIgnored(rb.transform);
                if (_rbSkip[i]) continue;
                rb.isKinematic = true;
                rb.detectCollisions = false;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            var joints = root.GetComponentsInChildren<Joint>(true);
            for (int i = 0; i < joints.Length; i++)
            {
                var j = joints[i];
                if (j == null) continue;
                j.breakForce = Mathf.Infinity;
                j.breakTorque = Mathf.Infinity;
                j.enableCollision = false;
            }
            _cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < _cols.Length; i++)
            {
                if (_cols[i] == null || IsIgnored(_cols[i].transform)) continue;
                _cols[i].enabled = false;
            }
            OpenDeck();
        }

        static bool HasSurfaceFxComponent(Transform tr)
        {
            var behs = tr.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behs.Length; i++)
            {
                var b = behs[i];
                if (b == null) continue;
                string tn = b.GetType().Name;
                if (tn == "DownwashEffect" || tn == "Downwash")
                    return true;
            }
            return false;
        }

        void CacheLocals()
        {
            var root = Drive;
            var all = root.GetComponentsInChildren<Transform>(true);
            if (_parts.Length > 0 && all.Length <= _parts.Length + 1)
            {
                ProtectGunParts();
                ProtectRadarParts();
                ProtectPropulsionParts();
                return;
            }
            int n = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || all[i] == root || IsIgnored(all[i])) continue;
                n++;
            }
            _parts = new Transform[n];
            _partPos = new Vector3[n];
            _partRot = new Quaternion[n];
            _partPar = new Transform[n];
            _partSkip = new bool[n];
            int k = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var tr = all[i];
                if (tr == null || tr == root || IsIgnored(tr)) continue;
                string nm = tr.name ?? "";
                bool skip = nm.IndexOf("Rotor", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Shaft", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Prop", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Fan", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Rotat", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Spinner", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Disc", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Disk", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Swash", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Gear", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Strut", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Arm", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Unsprung", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Sprung", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Hinge", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Split", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Airbrake", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Brake", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Turret", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Gun", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("Downwash", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("WaterWash", StringComparison.OrdinalIgnoreCase) >= 0
                    || nm.IndexOf("LandWash", StringComparison.OrdinalIgnoreCase) >= 0
                    || HasSurfaceFxComponent(tr);
                _parts[k] = tr;
                _partPar[k] = tr.parent;
                _partPos[k] = tr.localPosition;
                _partRot[k] = tr.localRotation;
                _partSkip[k] = skip;
                k++;
            }
            ProtectGunParts();
            ProtectRadarParts();
            ProtectPropulsionParts();
        }

        void HoldLocals()
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                var tr = _parts[i];
                if (tr == null) continue;
                var par = _partPar[i];
                if (par != null && tr.parent != par)
                    tr.SetParent(par, false);
                if (_partSkip[i]) continue;
                var wantPos = _partPos[i];
                var havePos = tr.localPosition;
                if (havePos.x != wantPos.x || havePos.y != wantPos.y || havePos.z != wantPos.z)
                    tr.localPosition = wantPos;
                var wantRot = _partRot[i];
                var haveRot = tr.localRotation;
                if (haveRot.x != wantRot.x || haveRot.y != wantRot.y || haveRot.z != wantRot.z || haveRot.w != wantRot.w)
                    tr.localRotation = wantRot;
            }
        }

        Component[] CollectFx(Type? t)
        {
            if (t == null) return Array.Empty<Component>();
            var raw = GetComponentsInChildren(t, true);
            var list = new System.Collections.Generic.List<Component>(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
                if (raw[i] != null) list.Add((Component)raw[i]);
            return list.ToArray();
        }

        internal void SetGhostVisible(bool on)
        {
            if (_rend == null || _rend.Length == 0)
                RefreshRenderers();
            for (int i = 0; i < _rend.Length; i++)
            {
                var r = _rend[i];
                if (r == null || IsLooseDebris(r)) continue;
                if (RendererForcedOff(r)) { r.enabled = false; TouchRend(r, "SetGhostVisible forcedOff"); continue; }
                if (on && _disabledInPrefab.Contains(r)) { TouchRend(r, "SetGhostVisible prefabOff"); continue; }
                r.enabled = on;
                TouchRend(r, "SetGhostVisible");
            }
            if (_ordnance)
            {
                for (int i = 0; i < _rend.Length; i++)
                {
                    var r = _rend[i];
                    if (r == null) continue;
                    if (RendererForcedOff(r)) { r.enabled = false; continue; }
                    if (on && _disabledInPrefab.Contains(r)) continue;
                    r.enabled = on;
                }
                if (on)
                {
                    foreach (var r in GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == null || _disabledInPrefab.Contains(r) || RendererForcedOff(r)) continue;
                        if (IsAmmoInactive(r.gameObject)) continue;
                        r.enabled = true;
                        r.gameObject.layer = 0;
                        if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
                    }
                    IgniteMissileFx();
                }
                ToggleOrdnanceFx(on);
            }
            if (!on)
            {
                HaltGuns(false);
                StopSurfaceFx(false);
                if (_air) ClearVapor(true);
            }
            else
                ResumeGuns();
            if (_visible != on)
            {
                _visible = on;
                bool icon = on;
                if (icon && _ship && ShipIsDead(Plugin.Clock.Time))
                    icon = false;
                Plugin.SetMapIcon(gameObject, icon);
            }
            ReapplyReplayHides();
        }

        static bool IsLooseDebris(Renderer r)
        {
            for (var t = r.transform; t != null; t = t.parent)
                if (t.name == "NOReplay_Debris") return true;
            return false;
        }

        internal void TryBoom(float t)
        {
            if (_boomed || !_ordnance || IsFlareTrack() || Track == null) return;
            float end = Track.RemovedAt;
            if (end < 0f && Track.Samples != null && Track.Samples.Count > 0)
                end = Track.Samples[Track.Samples.Count - 1].Time;
            if (end < 0f || t < end) return;
            _boomed = true;
            StopOrdnanceAudio();
            Plugin.ReleaseCameraIfOn(gameObject);
            PlayWarheadBoom(transform.position);
            SetGhostVisible(false);
        }

        internal bool IsTrackAlive()
        {
            if (Track == null || Track.Samples == null || Track.Samples.Count == 0)
                return false;
            float t = Plugin.Clock.Time;
            if (t < 0.05f) return false;
            float born = Track.Samples[0].Time;
            if (Track.SpawnAt > born) born = Track.SpawnAt;
            if (t < born) return false;
            // Explicit death from ACMI.
            if (Track.RemovedAt >= 0f && t >= Track.RemovedAt) return false;
            // No RemovedAt: stay alive until the replay ends.
            // (No static/moving distinction — all units get the same treatment.)
            float end = Plugin.CurrentDoc != null ? Plugin.CurrentDoc.Duration : 0f;
            if (end > 0f && t >= end + 0.05f) return false;
            return true;
        }

        bool TryComputeTrackVelocity(float t, out Vector3 vel)
        {
            vel = Vector3.zero;
            if (Track == null || Track.Samples == null || Track.Samples.Count < 2) return false;
            float t0 = Track.Samples[0].Time;
            float tEnd = Track.Samples[Track.Samples.Count - 1].Time;
            float ta = Mathf.Max(t0, t - 0.1f);
            float tb = Mathf.Min(tEnd, t + 0.1f);
            if (tb - ta < 0.01f) return false;
            if (!Track.TrySample(ta, out var sa) || !Track.TrySample(tb, out var sb)) return false;
            float dt = tb - ta;
            vel = new Vector3(sb.X - sa.X, sb.Y - sa.Y, sb.Z - sa.Z) / dt;
            return true;
        }

        void LateUpdate()
        {
            long t0 = ReplayPerf.Stamp();
            LateUpdateMotion();
            ReplayPerf.Add("ghost-late", ReplayPerf.Stamp() - t0);
        }

        void LateUpdateMotion()
        {
            if (PauseSettled())
            {
                if (PauseCameraMoved()) RefreshPauseSleep();
                HoldLadders();
                return;
            }
            LateUpdateMotionRun();
            NotePauseHeld();
        }

        int _pauseSerial = int.MinValue;
        bool _pauseReady;
        static Vector3 _pauseCam;
        static int _pauseCamFrame = -1;
        static bool _pauseCamMoved;

        bool PauseSettled()
        {
            var clock = Plugin.Clock;
            if (clock == null || Plugin.CurrentDoc == null || !clock.Paused)
            {
                _pauseReady = false;
                return false;
            }
            if (clock.SeekSerial != _pauseSerial)
            {
                _pauseSerial = clock.SeekSerial;
                _pauseReady = false;
                return false;
            }
            return _pauseReady;
        }

        void NotePauseHeld()
        {
            var clock = Plugin.Clock;
            if (clock != null && clock.Paused && Plugin.CurrentDoc != null)
            {
                _pauseSerial = clock.SeekSerial;
                _pauseReady = true;
            }
            else
                _pauseReady = false;
        }

        static bool PauseCameraMoved()
        {
            int frame = Time.frameCount;
            if (_pauseCamFrame == frame) return _pauseCamMoved;
            _pauseCamFrame = frame;
            var cam = Plugin.MainCamera();
            if (cam == null)
            {
                _pauseCamMoved = false;
                return false;
            }
            Vector3 p = cam.transform.position;
            _pauseCamMoved = (p - _pauseCam).sqrMagnitude > 0.01f;
            _pauseCam = p;
            return _pauseCamMoved;
        }

        void RefreshPauseSleep()
        {
            if (_ordnance || Track == null) return;
            if (IsFar())
            {
                if (!_asleep) EnterSleep();
            }
            else if (_asleep)
                ExitSleep();
        }

        void HoldLadders()
        {
            if (!_air) return;
            if (_ladderRescan < 3 && (Time.frameCount & 31) == 0)
            {
                _ladderRescan++;
                HideLoadoutBits();
            }
            else
                ReapplyLadders();
        }

        void LateUpdateMotionRun()
        {
            NoteSeekWake();
            long mark = ReplayPerf.Stamp();
            ApplyLock();
            ReplayPerf.Add("late-lock", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            if (_lasersBound && _lasers.Length > 0 && !_asleep)
                ShowLaserMounts();
            DriveGlass();
            ReplayPerf.Add("late-mount", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            if (Track == null) return;
            if (_ordnance) TickWings(Plugin.Clock.Time);
            NoteSpoolClock(Plugin.Clock.Time);
            bool groundBlast = !_ordnance && !_ship && !_air;
            // Vehicles, pallets, and ships. Aircraft and missiles keep their own death.
            bool partFx = !_ordnance && !_air;
            if (partFx && Plugin.Clock != null)
            {
                float nowFx = Plugin.Clock.Time;
                bool forward = Plugin.Clock.Speed >= 0f;
                AdvanceFires(nowFx, forward);
                if (groundBlast)
                    HoldRemovalWreck(nowFx);
                // A part blast does not hide the unit. The mesh waits for Visible=0.
                // Ships do not latch _boomed, so a compartment fire cannot skip the sink.
                AdvanceBlasts(nowFx, forward, latchWreck: false);
            }
            ReplayPerf.Add("late-fire", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            bool blastNow = false;
            if (!IsTrackAlive() || blastNow)
            {
                float nowDead = Plugin.Clock.Time;
                if (_ship && InScriptedSink(nowDead) && DriveScriptedShip(nowDead))
                {
                    ReplayPerf.Add("late-dead", ReplayPerf.Stamp() - mark);
                    return;
                }
                if (Plugin.CurrentDoc == null)
                    DestroyCasePattern();
                else
                    HideCasePattern();
                if (_ordnance) _ordWasAlive = false;
                float end = Track.RemovedAt;
                if (end < 0f && Track.Samples.Count > 0)
                    end = Track.Samples[Track.Samples.Count - 1].Time;
                if (_boomed && _ordnance && _boomClock >= 0f && nowDead < _boomClock - 0.05f)
                {
                    ClearBoom();
                    _boomed = false;
                }
                _boomClock = nowDead;
                // Part blasts already played above. Aircraft and missiles still
                // use the removal time. A ground hull stays up until Visible=0.
                if (!groundBlast && !_boomed && (end < 0f || nowDead >= end))
                {
                    _boomed = true;
                    if (_ordnance && !IsFlareTrack())
                    {
                        StopOrdnanceAudio();
                        Plugin.ReleaseCameraIfOn(gameObject);
                        PlayWarheadBoom(transform.position);
                    }
                    else if (!_ordnance && !_ship)
                    {
                        ArmScorch(end >= 0f ? end : nowDead);
                        PlayUnitWreckFx(transform.position, transform.rotation);
                        _scorchStamps.Clear();
                    }
                }
                if (_ship)
                {
                    ClearShipSplash();
                    StopShipFx(false);
                    StopGroundAudio();
                }
                OrphanLiveRounds();
                HaltGuns(false);
                if (_visible)
                {
                    if (!(_boomed && _ordnance))
                    {
                        Plugin.ReleaseCameraIfOn(gameObject);
                        StopOrdnanceAudio();
                    }
                    SetGhostVisible(false);
                }
                if (_air && !_neutral)
                    WindDownPowerplant();
                if (!_ordnance) TickStructural(false);
                if (_ordnance && !IsFlareTrack() && !DetonatedAt(Plugin.Clock.Time) && OrdnanceAudioDirty())
                    ArmOrdnanceAudio();
                ReplayPerf.Add("late-dead", ReplayPerf.Stamp() - mark);
                return;
            }
            ReplayPerf.Add("late-dead", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            _boomed = false;
            ClearBoom();
            if (!_ordnance && Plugin.Clock != null)
            {
                EnsureBlastTimes();
                if (BlastSchedule.Due(Plugin.Clock.Time, _blastTimes) == 0)
                {
                    if (_blastsPlayed != 0 || _spawnedWreck != null || _spawnedDamageFx.Count > 0)
                        ClearSpawnedWreck();
                    _blastsPlayed = 0;
                }
            }
            else if (!_ordnance)
                ClearSpawnedWreck();
            if (_ship && _splashGo != null)
                ClearShipSplash();
            if (_ship && !ShipIsDead(Plugin.Clock.Time))
                _sinkClock = Plugin.Clock.Time;
            if (_ordnance && !_ordWasAlive)
            {
                _ordWasAlive = true;
                ArmOrdnanceAudio();
            }
            if (IsFlareTrack())
            {
                SetGhostVisible(true);
                int kids = transform.childCount;
                if (_flareRends == null || kids != _flareKids || ((Time.frameCount + gameObject.GetInstanceID()) & 31) == 0)
                {
                    _flareRends = GetComponentsInChildren<Renderer>(true);
                    _flareKids = kids;
                }
                var rends = _flareRends;
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i];
                    if (r != null && !r.enabled) r.enabled = true;
                }
            }
            else if (!_visible) SetGhostVisible(true);
            if (_ship && ShipIsDead(Plugin.Clock.Time))
                Plugin.SetMapIcon(gameObject, false);
            ReplayPerf.Add("late-show", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            if (!Track.TrySample(Plugin.Clock.Time, out var s))
            {
                ReplayPerf.Add("late-sample", ReplayPerf.Stamp() - mark);
                return;
            }
            if (!_colsOff)
            {
                for (int i = 0; i < _cols.Length; i++)
                {
                    if (_cols[i] == null || IsIgnored(_cols[i].transform)) continue;
                    _cols[i].enabled = false;
                }
                _colsOff = true;
            }
            OpenDeck();
            bool coasted = TryVehicleCoast(Plugin.Clock.Time, out float cx, out float cy, out float cz, out var coastVel);
            TrackCoast.Apply(coasted, cx, cy, cz, s.X, s.Y, s.Z, out float gx, out float gy, out float gz);
            var p = Plugin.GlobalToLocal(gx, gy, gz);
            Quaternion q;
            if (s.HasQuat)
                q = new Quaternion(s.Qx, s.Qy, s.Qz, s.Qw);
            else if (Track.Samples.Count > 0 && Track.Samples[0].HasQuat)
                q = new Quaternion(Track.Samples[0].Qx, Track.Samples[0].Qy, Track.Samples[0].Qz, Track.Samples[0].Qw);
            else
                q = Quaternion.Euler(-s.Pitch, s.Yaw, -s.Roll);
            var drive = _drive != null ? _drive : transform;
            if (_air && Drive.childCount != _lastKids)
            {
                _lastKids = Drive.childCount;
                InvalidateGuns();
                RefreshRenderers();
                if (_visible) SetGhostVisible(true);
                _liveryPainted = false;
                CacheLocals();
                FreezePhysics();
                InvalidatePlaybackCaches();
                BindNozzles();
                BindMotion();
                ForgetHook();
                _nextGunScan = 0f;
                _nextRadarScan = 0f;
            }
            ReplayPerf.Add("late-sample", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            drive.SetPositionAndRotation(p, q);
            ReplayPerf.Add("late-pose", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();
            bool close = gameObject == Plugin._ghost || Plugin.AudioNearWorld(transform.position, 4500f);
            if (!_ordnance && _asleep)
            {
                QuietLasers();
                QuietChutes();
            }
            if (!_ordnance)
            {
                if (IsFar())
                {
                    if (!_asleep) EnterSleep();
                }
                else if (_asleep)
                    ExitSleep();
            }
            if (_ship) SyncCasePattern(drive);
            HoldLadders();
            if (_asleep && !_ordnance)
            {
                HoldAsleepBodies();
                _prevX = gx;
                _prevY = gy;
                _prevZ = gz;
                _prevLocalPos = p;
                _prevT = Plugin.Clock.Time;
                // The hull is hidden, but a part that already broke off still has to fall.
                if (_air) SyncBreakFx();
                ReplayPerf.Add("late-asleep", ReplayPerf.Stamp() - mark);
                return;
            }
            if (!_ordnance && close)
            {
                EnsureGunsCurrent(false);
                EnsureRadarsCurrent(false);
            }
            if (_air && close)
            {
                if (!_surfBound) CaptureSurfaceRest();
                if (!_liveryPainted && ((Time.frameCount + gameObject.GetInstanceID()) & 15) == 0)
                    PaintMissingLivery();
                HoldLocals();
                HoldAirbrakes();
            }
            if (close && _ship && ShipIsDead(Plugin.Clock.Time))
                QuietDeadShip(Plugin.Clock.Time);
            else if (close && VehicleIsDying(Plugin.Clock.Time))
            {
                OrphanLiveRounds();
                HaltGuns(false);
            }
            else if (close)
            {
                ReleaseDeadShipGuns();
                if (!_ordnance) AimGuns();
                TickGunVisuals();
            }
            if (close && !_ordnance && !_asleep)
            {
                DriveLasers();
                DriveChutes();
                DriveBay();
            }
            ReplayPerf.Add("late-weapons", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();

            float nowT = Plugin.Clock.Time;
            bool rewound = _prevT >= 0f && nowT + 0.02f < _prevT;
            if (rewound)
            {
                if (_ordnance)
                    _ordPrevT = -1f;
                else
                {
                    StopSurfaceFx(true);
                }
                if (TryComputeTrackVelocity(nowT, out var rVel))
                {
                    _velMs = rVel;
                    _spdMs = rVel.magnitude;
                }
                else
                {
                    _velMs = Vector3.zero;
                    _spdMs = 0f;
                }
                _prevX = gx;
                _prevY = gy;
                _prevZ = gz;
                _prevLocalPos = p;
                _prevT = nowT;
            }
            else if (_prevT < 0f)
            {
                if (TryComputeTrackVelocity(nowT, out var initVel))
                {
                    _velMs = initVel;
                    _spdMs = initVel.magnitude;
                }
                _prevX = gx;
                _prevY = gy;
                _prevZ = gz;
                _prevLocalPos = p;
                _prevT = nowT;
            }
            else if (nowT > _prevT)
            {
                float dtS = nowT - _prevT;
                if (dtS < 1.0f && (_prevX != 0f || _prevY != 0f || _prevZ != 0f))
                {
                    float dx = s.X - _prevX;
                    float dy = s.Y - _prevY;
                    float dz = s.Z - _prevZ;
                    _velMs = new Vector3(dx, dy, dz) / Mathf.Max(dtS, 0.001f);
                    _spdMs = _velMs.magnitude;
                }
                else if (TryComputeTrackVelocity(nowT, out var seekVel))
                {
                    _velMs = seekVel;
                    _spdMs = seekVel.magnitude;
                }
                _prevX = gx;
                _prevY = gy;
                _prevZ = gz;
                _prevLocalPos = p;
                _prevT = nowT;
            }

            if (close && _ordnance && _visible && !_ordAudioOn) IgniteMissileFx();
            if (close && _ordnance) TickOrdnanceAudio(s);

            if (coasted)
            {
                _velMs = coastVel;
                _spdMs = coastVel.magnitude;
            }
            Velocities[GetInstanceID()] = _velMs;
            bool velChanged = !_velAppliedSet || (_velMs - _velApplied).sqrMagnitude > 0.0001f;
            for (int i = 0; i < _rbs.Length; i++)
            {
                if (i < _rbSkip.Length && _rbSkip[i]) continue;
                var rb = _rbs[i];
                if (rb == null) continue;
                if (!rb.isKinematic) rb.isKinematic = true;
                if (rb.detectCollisions) rb.detectCollisions = false;
                if (!velChanged) continue;
                rb.velocity = _velMs;
                rb.angularVelocity = Vector3.zero;
            }
            if (velChanged)
            {
                _velApplied = _velMs;
                _velAppliedSet = true;
            }
            ReplayPerf.Add("late-body", ReplayPerf.Stamp() - mark);
            mark = ReplayPerf.Stamp();

            if (close && _air && !_neutral)
            {
                try { ApplyFx(s); }
                catch (Exception ex) { LogSubsystemOnce("ApplyFx", ex); }
            }
            else if (close)
            {
                WriteUnitMotion(_spdMs, _velMs);
                if (_ship && !_neutral)
                    DriveShipFx(_spdMs, _velMs);
                if (NearMe(350f))
                {
                    if (_ship) DriveShipAudio(_spdMs);
                    else if (!_ordnance) DriveVehicleAudio(_spdMs);
                }
                else if (!_ordnance)
                    StopGroundAudio();
            }
            if (close && !_ordnance && _visible)
            {
                try { TickRadars(); }
                catch (Exception ex) { LogSubsystemOnce("TickRadars", ex); }
            }
            if (close && !_ordnance)
            {
                try { TickStructural(true); }
                catch (Exception ex) { LogSubsystemOnce("TickStructural", ex); }
                try { TickAmmo(); }
                catch (Exception ex) { LogSubsystemOnce("TickAmmo", ex); }
                try { ReapplyInactiveOrdnance(); }
                catch (Exception ex) { LogSubsystemOnce("ReapplyInactiveOrdnance", ex); }
            }
            if (close)
            {
                try { DriveCarrier(nowT); }
                catch (Exception ex) { LogSubsystemOnce("Carrier", ex); }
            }
            ReplayPerf.Add("late-fx", ReplayPerf.Stamp() - mark);
        }

        int _subFail;

        void LogSubsystemOnce(string where, Exception ex)
        {
            int bit = where == "ApplyFx" ? 1
                : where == "TickRadars" ? 2
                : where == "TickStructural" ? 4
                : where == "TickAmmo" ? 8
                : where == "Vapor" ? 32
                : where == "Carrier" ? 64 : 16;
            if ((_subFail & bit) != 0) return;
            _subFail |= bit;
            Plugin.Log.LogWarning(where + " " + ex.GetType().Name + ": " + ex.Message);
        }

        float UnitExplosionAt()
        {
            if (Track == null) return -1f;
            return WreckMark.At(Track.BoomAt, Track.DyingAt, Track.RemovedAt, WreckMark.IsCookoff(Track.Name));
        }

        void EnsureBlastTimes()
        {
            if (ReferenceEquals(_blastTrack, Track)) return;
            _blastTrack = Track;
            _blastsPlayed = 0;
            var list = Track?.BoomTimes;
            if (list != null && list.Count > 0)
            {
                var kept = new List<float>(list.Count);
                float removed = Track != null ? Track.RemovedAt : -1f;
                // A Boom glued to Visible=0 with no Fire is the old wreck stamp.
                // A Fire earlier in the track means a later Boom on that line is the
                // killing explosion (a pallet's second hit), so it stays.
                bool keepKill = Track?.FireTimes != null && Track.FireTimes.Count > 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (!keepKill && BlastSchedule.OnRemoval(list[i], removed)) continue;
                    kept.Add(list[i]);
                }
                _blastTimes = kept.ToArray();
                return;
            }
            if (Track?.FireTimes != null && Track.FireTimes.Count > 0)
            {
                _blastTimes = Array.Empty<float>();
                return;
            }
            float one = UnitExplosionAt();
            _blastTimes = one >= 0f ? new[] { one } : Array.Empty<float>();
        }

        void AdvanceBlasts(float now, bool play, bool latchWreck = true)
        {
            EnsureBlastTimes();
            int due = BlastSchedule.Due(now, _blastTimes);
            if (due == _blastsPlayed) return;
            if (due > _blastsPlayed)
            {
                if (play)
                {
                    // The explosion only. The husk waits for Visible=0.
                    ArmScorchRange(_blastsPlayed, due);
                    PlayUnitWreckFx(transform.position, transform.rotation, spawnModel: false, destroyedFallback: false);
                    _scorchStamps.Clear();
                    LogUnitBoom(_blastTimes[due - 1], due);
                }
            }
            else
                ClearSpawnedWreck();
            _blastsPlayed = due;
            if (latchWreck)
                _boomed = due > 0;
        }

        static bool BurnOnly(ReplayObject track)
        {
            if (track.FireTimes != null && track.FireTimes.Count > 0) return false;
            if (track.BoomTimes == null || track.BoomTimes.Count == 0) return false;
            for (int i = 0; i < track.BoomTimes.Count; i++)
            {
                if (!BlastSchedule.OnRemoval(track.BoomTimes[i], track.RemovedAt)) return false;
            }
            return true;
        }

        void AdvanceFires(float now, bool play)
        {
            if (!ReferenceEquals(_fireTrack, Track))
            {
                StopCookoffFire();
                _fireTrack = Track;
                var list = Track?.FireTimes;
                if (list != null && list.Count > 0)
                    _fireTimes = list.ToArray();
                else if (Track != null && WreckMark.IsCookoff(Track.Name) && Track.DyingAt >= 0f
                    && BurnOnly(Track))
                    _fireTimes = new[] { Track.DyingAt };
                else
                    _fireTimes = Array.Empty<float>();
            }
            int due = BlastSchedule.Due(now, _fireTimes);
            if (due <= 0)
            {
                if (_cookFireOn) StopCookoffFire();
                return;
            }
            if (!_cookFireOn)
            {
                StartCookoffFire();
                if (RecordConfig.EnableLogging)
                    Plugin.Log?.LogInfo("Fire " + (Track?.Name ?? name)
                        + " at=" + _fireTimes[due - 1].ToString("0.00"));
            }
            bool removed = Track != null && BlastSchedule.RemovalDue(now, Track.RemovedAt);
            if (!removed && _fireCulled)
            {
                // The cull destroyed the light. Rebuild so a seek back shows the burning truck.
                StopCookoffFire();
                StartCookoffFire();
            }
            if (removed && now > Track!.RemovedAt + FireLinger())
            {
                StopCookoffFire();
                return;
            }
            bool running = play && Plugin.Clock != null && !Plugin.Clock.Paused && Plugin.Clock.Speed > 0.001f;
            bool jump = Plugin.Clock == null || Plugin.Clock.Speed < 0f || FireClockJumped(now);
            if (jump)
                ScrubCookoffFire(now, removed, running);
            else
                DriveCookoffFire(now, removed, running);
            _fireSimClock = now;
        }

        float FireLinger()
        {
            float linger = 0.5f;
            float born = _fireTimes.Length > 0 ? _fireTimes[0] : 0f;
            float removed = Track != null ? Track.RemovedAt : born;
            for (int i = 0; i < _cookFire.Count; i++)
            {
                var f = _cookFire[i];
                if (f.StopOnCull)
                {
                    if (f.Life > linger) linger = f.Life;
                    continue;
                }
                float end = 0f;
                for (int s = 0; s < f.Fade.Length; s++)
                {
                    if (f.Fade[s] <= 0f) continue;
                    float clear = FireFade.ClearAt(f.Gate[s], f.Fade[s], f.Life);
                    float after = clear - (removed - born);
                    if (after > end) end = after;
                }
                // Neither stop nor fade: the emitters stay. Cap the replay copy so it cannot run for the whole file.
                if (end <= 0f) end = Mathf.Max(f.Life, 12f);
                if (end > linger) linger = end;
            }
            return linger;
        }

        bool FireClockJumped(float now)
        {
            if (_fireSimClock < 0f) return true;
            float speed = Plugin.Clock != null ? Mathf.Abs(Plugin.Clock.Speed) : 1f;
            float step = Time.unscaledDeltaTime * Mathf.Max(speed, 0.01f);
            float d = now - _fireSimClock;
            // A steady reverse step is a fraction of a second. Rebuilding the
            // whole particle history for that step freezes the frame.
            if (d < -0.001f) return d < -0.35f;
            return d > Mathf.Max(0.35f, step * 4f);
        }

        static FieldInfo? _cookFx;
        static FieldInfo? _cookStop;
        static FieldInfo? _cookBehaviours;
        static PropertyInfo? _psMain;
        static PropertyInfo? _psSimSpeed;
        static MethodInfo? _psSimulate;
        static bool _firePsBound;
        int _fadeTick = -1;
        static int _staticMask = int.MinValue;

        sealed class CookFlame
        {
            public GameObject Go = null!;
            public Transform? Anchor;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public bool StopOnCull;
            public float Life = 2f;
            public Component[] Systems = Array.Empty<Component>();
            public float[] Fade = Array.Empty<float>();
            public float[] Gate = Array.Empty<float>();
            public bool Culled;
            public bool GroundChecked;
            public bool Grounded;
            public Color[] BaseColor = Array.Empty<Color>();
            public bool ColorReady;
        }

        void StartCookoffFire()
        {
            _cookFireOn = true;
            _cookFirePaused = false;
            _fireCulled = false;
            _fireCullLogged = false;
            _fireSimClock = -1f;
            _fireSimSpeed = -999f;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            _cookFx ??= typeof(UnitPart).GetField("damageEffects", flags);
            ArmScorch(Plugin.Clock != null ? Plugin.Clock.Time : 0f);
            int n = 0;
            foreach (var part in GetComponentsInChildren<UnitPart>(true))
            {
                if (part == null || _cookFx?.GetValue(part) is not System.Collections.IList list) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is not DamageEffect effect || effect.prefab == null) continue;
                    if (effect.prefab.GetComponent<DamageParticles>() == null) continue;
                    // An inactive parent keeps Awake from starting DetachTimer on real time.
                    var quiet = new GameObject("NOReplay_FireHold");
                    quiet.SetActive(false);
                    var go = UnityEngine.Object.Instantiate(effect.prefab, quiet.transform);
                    ReplayPerf.Born(LifeKind.Explosion);
                    var flame = ReadCookFlame(go, part.transform, flags);
                    go.transform.SetParent(part.transform, false);
                    go.transform.localPosition = flame.LocalPos;
                    go.transform.localRotation = flame.LocalRot;
                    UnityEngine.Object.Destroy(quiet);
                    TakeScorches(go);
                    go.SetActive(true);
                    PinSmokeToDatum(go);
                    _cookFire.Add(flame);
                    n++;
                }
            }
            _scorchStamps.Clear();
            if (n == 0 && RecordConfig.EnableLogging)
                Plugin.Log?.LogInfo("Fire " + (Track?.Name ?? name) + " no prefab");
        }

        static CookFlame ReadCookFlame(GameObject go, Transform anchor, System.Reflection.BindingFlags flags)
        {
            var flame = new CookFlame
            {
                Go = go,
                Anchor = anchor,
                LocalPos = go.transform.localPosition,
                LocalRot = go.transform.localRotation
            };
            _cookStop ??= typeof(DamageParticles).GetField("stopWhenParentCulled", flags);
            _cookBehaviours ??= typeof(DamageParticles).GetField("systemBehaviours", flags);
            var parts = go.GetComponentsInChildren<DamageParticles>(true);
            var fades = new List<float>();
            var gates = new List<float>();
            var systems = new List<Component>();
            for (int i = 0; i < parts.Length; i++)
            {
                var dp = parts[i];
                if (dp == null) continue;
                if (_cookStop?.GetValue(dp) is bool stop && stop) flame.StopOnCull = true;
                if (_cookBehaviours?.GetValue(dp) is not System.Array behaviours) continue;
                for (int b = 0; b < behaviours.Length; b++)
                {
                    var beh = behaviours.GetValue(b);
                    if (beh == null) continue;
                    var bt = beh.GetType();
                    float fade = bt.GetField("fadeDuration", flags)?.GetValue(beh) is float fd ? fd : 0f;
                    if (bt.GetField("system", flags)?.GetValue(beh) is not Component sys) continue;
                    float dur = ParticleMainFloat(sys, "duration");
                    float life = ParticleLife(sys);
                    if (life > flame.Life) flame.Life = life;
                    systems.Add(sys);
                    fades.Add(fade);
                    gates.Add(dur - fade);
                }
            }
            if (systems.Count == 0)
            {
                var pt = ParticleType();
                if (pt != null)
                {
                    foreach (var c in go.GetComponentsInChildren(pt, true))
                    {
                        if (c is not Component sys) continue;
                        float life = ParticleLife(sys);
                        if (life > flame.Life) flame.Life = life;
                        systems.Add(sys);
                        fades.Add(0f);
                        gates.Add(0f);
                    }
                }
            }
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] != null) UnityEngine.Object.Destroy(parts[i]);
            flame.Systems = systems.ToArray();
            flame.Fade = fades.ToArray();
            flame.Gate = gates.ToArray();
            return flame;
        }

        void StopCookoffFire()
        {
            _cookFireOn = false;
            _cookFirePaused = false;
            _fireCulled = false;
            _fireCullLogged = false;
            _fireSimClock = -1f;
            _fireSimSpeed = -999f;
            for (int i = 0; i < _cookFire.Count; i++)
            {
                var go = _cookFire[i].Go;
                if (go != null)
                {
                    ReplayPerf.Died(LifeKind.Explosion);
                    UnityEngine.Object.Destroy(go);
                }
            }
            _cookFire.Clear();
        }

        void DriveCookoffFire(float now, bool removed, bool running)
        {
            float speed = Plugin.Clock != null ? Mathf.Abs(Plugin.Clock.Speed) : 1f;
            if (Mathf.Abs(speed - _fireSimSpeed) > 0.01f)
            {
                _fireSimSpeed = speed;
                for (int i = 0; i < _cookFire.Count; i++)
                    SetFlameSpeed(_cookFire[i], running ? speed : 0f);
            }
            if (removed && !_fireCulled)
                CullCookoffFire(now, live: true, running: running);
            else if (running && !_fireCulled && _fireSimClock < 0f)
            {
                _cookFirePaused = true;
                HoldFlames(false);
            }
            else if (!running)
                HoldFlames(true);
            else if (_cookFirePaused)
                HoldFlames(false);
            if (_fireCulled)
            {
                float born = _fireTimes.Length > 0 ? _fireTimes[0] : now;
                int tick = (int)(now - born);
                if (tick != _fadeTick)
                {
                    _fadeTick = tick;
                    for (int i = 0; i < _cookFire.Count; i++)
                        if (!_cookFire[i].StopOnCull && _cookFire[i].Grounded)
                            ApplyFlameFade(_cookFire[i], now - born);
                }
            }
        }

        void ScrubCookoffFire(float now, bool removed, bool running)
        {
            float born = _fireTimes.Length > 0 ? _fireTimes[0] : now;
            float emit = removed && Track != null ? Mathf.Max(0f, Track.RemovedAt - born) : Mathf.Max(0f, now - born);
            float tail = removed && Track != null ? Mathf.Max(0f, now - Track.RemovedAt) : 0f;
            float speed = Mathf.Abs(Plugin.Clock != null ? Plugin.Clock.Speed : 1f);
            for (int i = 0; i < _cookFire.Count; i++)
            {
                var f = _cookFire[i];
                if (f.Go == null) continue;
                PlaceFlame(f, removed);
                // StopEmitting when the prefab says so, or when the ground ray misses.
                bool stop = removed && (f.StopOnCull || !f.Grounded);
                for (int s = 0; s < f.Systems.Length; s++)
                {
                    var ps = f.Systems[s];
                    if (ps == null) continue;
                    SetSimSpeed(ps, 1f);
                    EnableParticleEmission(ps);
                    SimulateParticles(ps, emit, restart: true, precise: true);
                    if (stop)
                        DisableParticleEmission(ps);
                    if (tail > 0.02f)
                        SimulateParticles(ps, tail, restart: false, precise: tail > 0.5f);
                    SetSimSpeed(ps, running ? speed : 0f);
                    // Play resumes a paused system. Emission stays off after the cull, so it does not restart the fire.
                    if (running) PlayParticleSystem(ps);
                    else PauseOne(ps);
                }
                if (removed && !stop)
                    ApplyFlameFade(f, now - born);
            }
            _fireCulled = removed;
            _fireSimSpeed = running ? Mathf.Abs(Plugin.Clock != null ? Plugin.Clock.Speed : 1f) : 0f;
            _cookFirePaused = !running;
            if (removed) LogFireCull();
        }

        void CullCookoffFire(float now, bool live, bool running)
        {
            float born = _fireTimes.Length > 0 ? _fireTimes[0] : now;
            for (int i = 0; i < _cookFire.Count; i++)
            {
                var f = _cookFire[i];
                if (f.Go == null || f.Culled) continue;
                PlaceFlame(f, true);
                bool stop = f.StopOnCull || !f.Grounded;
                for (int s = 0; s < f.Systems.Length; s++)
                {
                    var ps = f.Systems[s];
                    if (ps == null) continue;
                    if (stop)
                    {
                        // ParticleSystem.Stop() is StopEmitting. Particles already born live out their lifetime.
                        DisableParticleEmission(ps);
                        StopParticleSystem(ps, false);
                    }
                    SetSimSpeed(ps, running ? Mathf.Abs(Plugin.Clock != null ? Plugin.Clock.Speed : 1f) : 0f);
                    if (!running) PauseOne(ps);
                }
                if (!stop)
                    ApplyFlameFade(f, now - born);
            }
            _fireCulled = true;
            _cookFirePaused = !running;
            if (live) LogFireCull();
        }

        void PlaceFlame(CookFlame f, bool culled)
        {
            if (f.Go == null) return;
            if (!culled)
            {
                if (f.Culled && f.Anchor != null)
                {
                    f.Go.transform.SetParent(f.Anchor, false);
                    f.Go.transform.localPosition = f.LocalPos;
                    f.Go.transform.localRotation = f.LocalRot;
                }
                f.Culled = false;
                return;
            }
            if (f.Culled) return;
            // A scene root in world simulation space stays on screen when the
            // origin jumps. Datum carries the column with the terrain.
            var datum = Plugin.Datum;
            f.Go.transform.SetParent(datum != null ? datum : null, true);
            PinSmokeToDatum(f.Go);
            var lights = f.Go.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) UnityEngine.Object.Destroy(lights[i].gameObject);
            if (!f.StopOnCull && !f.GroundChecked)
            {
                f.GroundChecked = true;
                int mask = StaticMask();
                var t = f.Go.transform;
                if (mask != 0 && Physics.Linecast(t.position + Vector3.up * 10f, t.position - Vector3.up * 30f, out var hit, mask))
                {
                    t.position = hit.point;
                    f.Grounded = true;
                }
            }
            f.Culled = true;
        }

        static void PinSmokeToDatum(GameObject go)
        {
            var datum = Plugin.Datum;
            if (go == null || datum == null) return;
            var pt = ParticleType();
            if (pt == null) return;
            BindFireParticles();
            foreach (var c in go.GetComponentsInChildren(pt, true))
            {
                if (c == null) continue;
                try
                {
                    var main = _psMain?.GetValue(c);
                    if (main == null) continue;
                    var space = main.GetType().GetProperty("simulationSpace");
                    var custom = main.GetType().GetProperty("customSimulationSpace");
                    if (space != null)
                        space.SetValue(main, Enum.Parse(space.PropertyType, "Custom"));
                    custom?.SetValue(main, datum);
                    _psMain?.SetValue(c, main);
                }
                catch { }
            }
        }

        internal int ReportLooseSmoke()
        {
            var datum = Plugin.Datum;
            int n = 0;
            n += ReportLooseSmokeOn(_cookFire, datum);
            for (int i = 0; i < _spawnedDamageFx.Count; i++)
            {
                var go = _spawnedDamageFx[i];
                if (go == null) continue;
                n += ReportLooseSmokeObject(go, datum);
            }
            return n;
        }

        int ReportLooseSmokeOn(System.Collections.Generic.List<CookFlame> flames, Transform datum)
        {
            int n = 0;
            for (int i = 0; i < flames.Count; i++)
            {
                var go = flames[i].Go;
                if (go == null) continue;
                n += ReportLooseSmokeObject(go, datum);
            }
            return n;
        }

        int ReportLooseSmokeObject(GameObject go, Transform datum)
        {
            var pt = ParticleType();
            if (pt == null || go == null) return 0;
            BindFireParticles();
            int n = 0;
            string who = Track != null && !string.IsNullOrEmpty(Track.Name) ? Track.Name : name;
            foreach (var c in go.GetComponentsInChildren(pt, true))
            {
                if (c is not Component ps) continue;
                string space = "?";
                try
                {
                    var main = _psMain?.GetValue(ps);
                    space = main?.GetType().GetProperty("simulationSpace")?.GetValue(main)?.ToString() ?? "?";
                }
                catch { }
                var parent = ps.transform.parent;
                bool underDatum = datum != null && (ps.transform == datum || ps.transform.IsChildOf(datum));
                bool world = string.Equals(space, "World", StringComparison.Ordinal);
                bool loose = parent == null || (!underDatum && ps.GetComponentInParent<ReplayGhost>() == null);
                if (!world && !loose) continue;
                if (!RecordConfig.EnableLogging) continue;
                string parentName = parent == null ? "null" : parent.name;
                Plugin.Log?.LogInfo("Smoke origin " + ps.gameObject.name
                    + " parent=" + parentName
                    + " simSpace=" + space
                    + " owner=" + who);
                n++;
            }
            return n;
        }

        void LogFireCull()
        {
            if (_fireCullLogged) return;
            _fireCullLogged = true;
            if (!RecordConfig.EnableLogging) return;
            bool stop = true;
            for (int i = 0; i < _cookFire.Count; i++)
                if (!_cookFire[i].StopOnCull && _cookFire[i].Grounded) stop = false;
            float at = Track != null && Track.RemovedAt >= 0f ? Track.RemovedAt : _fireSimClock;
            Plugin.Log?.LogInfo("Fire-Cull " + (Track?.Name ?? name)
                + " at=" + at.ToString("0.00")
                + " stop=" + (stop ? "1" : "0"));
        }

        void HoldFlames(bool paused)
        {
            if (paused == _cookFirePaused) return;
            _cookFirePaused = paused;
            for (int i = 0; i < _cookFire.Count; i++)
            {
                var systems = _cookFire[i].Systems;
                if (paused) PauseParticleSystems(systems);
                else
                {
                    for (int p = 0; p < systems.Length; p++)
                        PlayParticleSystem(systems[p]);
                }
            }
        }

        void SetFlameSpeed(CookFlame f, float speed)
        {
            for (int i = 0; i < f.Systems.Length; i++)
                SetSimSpeed(f.Systems[i], speed);
        }

        static void SetSimSpeed(Component? ps, float speed)
        {
            if (ps == null) return;
            BindFireParticles();
            try { _psSimSpeed?.SetValue(ps, speed); } catch { }
        }

        static void SimulateParticles(Component ps, float seconds, bool restart, bool precise)
        {
            if (seconds < 0f) seconds = 0f;
            BindFireParticles();
            if (_psSimulate == null) return;
            try { _psSimulate.Invoke(ps, new object[] { seconds, false, restart, precise }); }
            catch { }
        }

        static void BindFireParticles()
        {
            if (_firePsBound) return;
            _firePsBound = true;
            var pt = ParticleType();
            if (pt == null) return;
            _psMain = pt.GetProperty("main");
            _psSimSpeed = pt.GetProperty("simulationSpeed");
            _psSimulate = pt.GetMethod("Simulate", new[] { typeof(float), typeof(bool), typeof(bool), typeof(bool) });
        }

        static float ParticleLife(Component ps)
        {
            float max = ParticleCurve(ps, "startLifetime", "constantMax");
            float cons = ParticleCurve(ps, "startLifetime", "constant");
            float life = max > cons ? max : cons;
            return life > 0.05f ? life : 2f;
        }

        static float ParticleMainFloat(Component ps, string prop)
        {
            BindFireParticles();
            try
            {
                var main = _psMain?.GetValue(ps);
                if (main == null) return 0f;
                var value = main.GetType().GetProperty(prop)?.GetValue(main);
                return value is float f ? f : 0f;
            }
            catch { return 0f; }
        }

        static float ParticleCurve(Component ps, string prop, string field)
        {
            BindFireParticles();
            try
            {
                var main = _psMain?.GetValue(ps);
                if (main == null) return 0f;
                var curve = main.GetType().GetProperty(prop)?.GetValue(main);
                if (curve == null) return 0f;
                var value = curve.GetType().GetProperty(field)?.GetValue(curve);
                return value is float f ? f : 0f;
            }
            catch { return 0f; }
        }

        static void ApplyFlameFade(CookFlame f, float elapsed)
        {
            if (f.BaseColor.Length != f.Systems.Length)
                f.BaseColor = new Color[f.Systems.Length];
            for (int i = 0; i < f.Systems.Length && i < f.Fade.Length; i++)
            {
                if (f.Fade[i] <= 0f || f.Systems[i] == null) continue;
                float opacity = FireFade.Opacity(elapsed, f.Gate[i], f.Fade[i]);
                try
                {
                    BindFireParticles();
                    var main = _psMain?.GetValue(f.Systems[i]);
                    if (main == null) continue;
                    var sc = main.GetType().GetProperty("startColor");
                    var grad = sc?.GetValue(main);
                    if (grad == null || sc == null) continue;
                    var color = grad.GetType().GetProperty("color");
                    if (color?.GetValue(grad) is not Color c) continue;
                    if (!f.ColorReady)
                        f.BaseColor[i] = c;
                    var faded = f.BaseColor[i];
                    faded.a = f.BaseColor[i].a * opacity;
                    color.SetValue(grad, faded);
                    sc.SetValue(main, grad);
                    _psMain?.SetValue(f.Systems[i], main);
                }
                catch { }
            }
            f.ColorReady = true;
        }

        static int StaticMask()
        {
            if (_staticMask != int.MinValue) return _staticMask;
            _staticMask = 0;
            try
            {
                var t = Plugin.FindGameType("PhysicsLayers");
                var f = t?.GetField("StaticsMask", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (f?.GetValue(null) is LayerMask mask) _staticMask = mask.value;
            }
            catch { _staticMask = 0; }
            return _staticMask;
        }

        void LogUnitBoom(float at, int n)
        {
            bool cook = WreckMark.IsCookoff(Track?.Name);
            bool recorded = Track != null && Track.BoomTimes != null && Track.BoomTimes.Count > 0;
            string src = recorded ? "boom" : WreckMark.Source(Track?.BoomAt ?? -1f, Track?.DyingAt ?? -1f, cook);
            Plugin.Log?.LogDebug("Boom " + (Track?.Name ?? name)
                + " at=" + at.ToString("0.00")
                + " cook=" + (cook ? "1" : "0")
                + " src=" + src
                + " n=" + n.ToString());
        }

        internal bool VehicleIsDying(float t)
        {
            if (_air || _ship || _ordnance || Track == null) return false;
            if (Track.DyingAt < 0f) return false;
            return t + 0.0001f >= Track.DyingAt;
        }

        bool TryVehicleCoast(float time, out float x, out float y, out float z, out Vector3 vel)
        {
            x = 0f;
            y = 0f;
            z = 0f;
            vel = Vector3.zero;
            if (_air || _ship || _ordnance || Track == null) return false;
            if (Track.KilledAt >= 0f || Track.RemovedAt < 0f) return false;
            var samples = Track.Samples;
            int n = samples.Count;
            if (n < 2) return false;
            var a = samples[n - 2];
            var b = samples[n - 1];
            if (!TrackCoast.Try(time, Track.RemovedAt, a.Time, a.X, a.Y, a.Z, b.Time, b.X, b.Y, b.Z,
                    out x, out y, out z, out float vx, out float vy, out float vz))
                return false;
            vel = new Vector3(vx, vy, vz);
            return true;
        }

        bool _rbHeld;

        void HoldAsleepBodies()
        {
            if (_rbHeld) return;
            _rbHeld = true;
            for (int i = 0; i < _rbs.Length; i++)
            {
                var rb = _rbs[i];
                if (rb == null || IsIgnored(rb.transform)) continue;
                rb.isKinematic = true;
                rb.detectCollisions = false;
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        int _seenSeek = -1;

        void NoteSeekWake()
        {
            var clock = Plugin.Clock;
            if (clock == null) return;
            int serial = clock.SeekSerial;
            if (serial == _seenSeek) return;
            _seenSeek = serial;
            if (_asleep) ExitSleep();
        }

        bool IsFar()
        {
            var cam = Plugin.MainCamera();
            if (cam == null) return false;
            if (gameObject == Plugin._ghost) return false;
            float lim = _ordnance ? AirVis : GroundVis;
            return (transform.position - cam.transform.position).sqrMagnitude > lim * lim;
        }

        bool[] _sleepChildOn = Array.Empty<bool>();

        void EnterSleep()
        {
            _asleep = true;
            HaltGuns(false);
            QuietLasers();
            SilenceSources();
            SetVisible(false);
            var tr = transform;
            int n = tr.childCount;
            if (_sleepChildOn.Length < n)
                _sleepChildOn = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var ch = tr.GetChild(i);
                bool on = ch != null && ch.gameObject.activeSelf;
                _sleepChildOn[i] = on;
                if (ch != null) ch.gameObject.SetActive(false);
            }
        }

        void ExitSleep()
        {
            _asleep = false;
            _rbHeld = false;
            var tr = transform;
            int n = tr.childCount;
            for (int i = 0; i < n; i++)
            {
                var ch = tr.GetChild(i);
                if (ch == null) continue;
                // Only children that were on before the sleep come back.
                // A boarding ladder that the prefab or HideLoadoutBits left off stays off.
                bool was = i < _sleepChildOn.Length && _sleepChildOn[i];
                if (was && !IsLoadoutProp(ch.name))
                    ch.gameObject.SetActive(true);
            }
            SetVisible(true);
            ResumeGuns();
            ReapplyReplayHides();
            HideLoadoutBits();
            if (!_air && !_ship && !_ordnance)
                Plugin.KillLaserBeams(gameObject);
        }

        void SetVisible(bool on)
        {
            if (_visible == on) return;
            _visible = on;
            if (!on)
                StopSurfaceFx(false);
            for (int i = 0; i < _rend.Length; i++)
            {
                var r = _rend[i];
                if (r == null) continue;
                if (on && (RendererForcedOff(r) || _disabledInPrefab.Contains(r))) continue;
                r.enabled = on;
            }
            if (on) ReapplyInactiveOrdnance();
        }

        void BindMotion()
        {
            Bind();
            var list = new List<SpeedWrite>();
            var units = new List<Component>();
            var behs = GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behs.Length; i++)
            {
                var c = behs[i];
                if (c == null) continue;
                var ct = c.GetType();
                var f = FindInstField(ct, "speed");
                if (f != null && f.FieldType == typeof(float))
                    list.Add(new SpeedWrite { Target = c, Set = FieldFast.FloatSetter(f) });
                if (_unitType != null && _unitType.IsAssignableFrom(ct))
                    units.Add(c);
                else if (ct.Name == "Aircraft" || ct.Name == "Ship" || ct.Name == "GroundVehicle")
                    units.Add(c);
                if (_aircraftComp == null && ct.Name == "Aircraft")
                    _aircraftComp = c;
            }
            _speeds = list.ToArray();
            _unitComps = units.ToArray();
            _motionRbs = GetComponentsInChildren<Rigidbody>(true);
            _motionBound = true;
        }

        internal void InvalidatePlaybackCaches()
        {
            _motionBound = false;
            _engineListReady = false;
            _nozzlesBound = false;
            _ignitionBound = false;
            _throttleBound = false;
        }

        void WriteUnitMotion(float spdMs, Vector3 vel)
        {
            if (!_motionBound) BindMotion();
            for (int i = 0; i < _speeds.Length; i++)
            {
                try { _speeds[i].Set(_speeds[i].Target, spdMs); } catch { }
            }
            for (int i = 0; i < _motionRbs.Length; i++)
            {
                var rb = _motionRbs[i];
                if (rb == null) continue;
                try
                {
                    rb.velocity = vel;
                    rb.angularVelocity = Vector3.zero;
                }
                catch { }
            }

            if (_unitComps.Length > 0)
            {
                bool active = _visible && !_neutral && IsTrackAlive();
                float detail = 0f;
                if (active)
                {
                    var cam = Plugin.MainCamera();
                    if (cam != null)
                    {
                        float dist = Vector3.Distance(transform.position, cam.transform.position);
                        detail = Mathf.Max(2f, 2500f / Mathf.Max(dist, 1f));
                    }
                    else
                    {
                        detail = 100f;
                    }
                }

                for (int i = 0; i < _unitComps.Length; i++)
                {
                    var u = _unitComps[i];
                    if (u == null) continue;
                    try
                    {
                        if (_fUnitDisplayDetail != null) FieldFast.SetFloat(_fUnitDisplayDetail, u, detail);
                    }
                    catch { }
                    try
                    {
                        if (_fUnitAirDensity != null) FieldFast.SetFloat(_fUnitAirDensity, u, 1f);
                    }
                    catch { }
                }

                if (_air && active && Time.unscaledTime >= _nextRadarAltAt)
                {
                    _nextRadarAltAt = Time.unscaledTime + 0.05f;
                    bool updatedAlt = false;
                    if (_aircraftComp != null && _mCheckRadarAlt != null)
                    {
                        try
                        {
                            if (_checkRadarAlt == null) _checkRadarAlt = FieldFast.Call(_mCheckRadarAlt);
                            _checkRadarAlt?.Invoke(_aircraftComp);
                            updatedAlt = true;
                        }
                        catch { }
                    }
                    if (_fUnitRadarAlt != null)
                    {
                        const int surfaceMask = (1 << 6) | (1 << 13); // StaticsMask | ShipsMask
                        if (Physics.Raycast(transform.position, Vector3.down, out var hit, 5000f, surfaceMask, QueryTriggerInteraction.Ignore))
                        {
                            for (int i = 0; i < _unitComps.Length; i++)
                            {
                                var u = _unitComps[i];
                                if (u == null) continue;
                                try
                                {
                                    float cur = float.MaxValue;
                                    if (updatedAlt && TryReadFloat(_fUnitRadarAlt, u, out float ca)) cur = ca;
                                    if (hit.distance < cur || !updatedAlt)
                                        FieldFast.SetFloat(_fUnitRadarAlt, u, hit.distance);
                                }
                                catch { }
                            }
                        }
                        else if (!updatedAlt)
                        {
                            float fallbackAlt = ReadAgl();
                            for (int i = 0; i < _unitComps.Length; i++)
                            {
                                var u = _unitComps[i];
                                if (u == null) continue;
                                try { FieldFast.SetFloat(_fUnitRadarAlt, u, fallbackAlt); } catch { }
                            }
                        }
                    }
                }
            }
        }

        static MethodInfo? _mSetGearBool;
        static Type? _aircraftType;
        static Action<object>? _checkRadarAlt;
    }
}