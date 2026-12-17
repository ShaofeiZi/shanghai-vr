using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using InputSystem = UnityEngine.InputSystem.InputSystem;
using SystemInputDevice = UnityEngine.InputSystem.InputDevice;
using InputDeviceChange = UnityEngine.InputSystem.InputDeviceChange;

namespace ShanghaiVR
{
    public enum MenuPage
    {
        Home = 0,
        Missions = 1,
        Settings = 2,
        Assist = 3,
        Controls = 4,
        ConfirmNewCampaign = 5,
        ConfirmSwitchMission = 6
    }

    /// <summary>
    /// Native OpenXR (PICO 4 Ultra) player controller:
    /// Right trigger = shoot / capture photo, A/X = start / restart / switch equipment,
    /// left trigger = reload, B/Y = pause / resume. Head and hands remain fully tracked.
    /// </summary>
    public partial class VRPlayerController : MonoBehaviour
    {
        [Header("XR Rig References")]
        public Transform XROrigin;
        public Transform HeadCamera;
        public Transform RightController;
        public Transform LeftController;

        [Header("Handheld Models")]
        public GameObject SmgModel;
        public GameObject FoldingCameraModel;
        public GameObject WeaponsKit;
        public GameObject VehiclesKit;
        public Transform PlayerMuzzlePoint;

        [Header("Enemy & Civilian Prefabs (Imported Character GLBs)")]
        public GameObject SoldierPrefab;
        public GameObject OfficerPrefab;
        public GameObject MachineGunnerPrefab;
        public GameObject RoninPrefab;
        public GameObject BossSamuraiPrefab;
        public GameObject NinjaPrefab;
        public GameObject BioSoldierPrefab;
        public GameObject CivilianPrefab;

        [Header("Layer Masks")]
        public LayerMask ObstacleMask = ~0;

        public GameSimulation Sim { get; private set; }
        public ShanghaiRouteEncounter RouteEncounter { get; private set; }
        public bool SafetyPaused { get; private set; }
        public Transform ActiveWeaponTransform => _weaponVisuals != null ? _weaponVisuals.ActiveTransform : SmgModel != null ? SmgModel.transform : null;
        public Transform ActiveMuzzlePoint => _weaponVisuals != null ? _weaponVisuals.ActiveMuzzle : PlayerMuzzlePoint;
        public Vector3 AimPoint { get; private set; }
        public bool AimBlocked { get; private set; }
        public bool AimObserverBlocked { get; private set; }
        public float ReticleScale { get; private set; } = 1f;
        public bool ReticleVisible { get; private set; } = true;
        public bool LeftGrenadeHeld => _leftGrenadeHeld;
        public Vector3 LeftGrenadeVelocity => _leftGrenadeVelocity;
        public Vector3 LeftGrenadePreviewPoint => _leftGrenadeShot.Point;
        public Vector3 LeftGrenadeOrigin => _leftGrenadeShot.Ray.origin;
        public bool LeftGrenadeBlocked => _leftGrenadeHeld && _leftGrenadeShot.Blocked;
        public int LeftGrenadePreviewCount => _leftGrenadeShot.PathCount;
        public bool RifleAdsActive => _rifleAdsActive;
        public int SelectedMission { get; private set; }
        public bool HasCheckpoint => !string.IsNullOrEmpty(_checkpointJson);
        public bool LegacyCameraEnabled => Sim != null && Sim.LegacyCameraEnabled;
        public float SecondaryQuitProgress =>
            Sim != null && Sim.Phase != GamePhase.Ready && isActiveAndEnabled &&
            _hasFocus && !_applicationPaused && !SafetyPaused &&
            !_secondaryLongUsed && _secondaryDownAt >= 0f
                ? Mathf.Clamp01(Mathf.Max(0f, Time.unscaledTime - _secondaryDownAt) / 1.2f)
                : 0f;
        public string SafetyMessage
        {
            get
            {
                if (!string.IsNullOrEmpty(_safetyReason)) return _safetyReason;
                if (!SafetyPaused) return string.Empty;
                return Sim != null && Sim.Phase == GamePhase.Paused
                    ? "追踪已恢复。松开按键，再按 B / Y 继续。"
                    : "追踪已恢复。松开按键，再按 A / X 开始。";
            }
        }

        private readonly Dictionary<string, EnemyController> _enemyControllers = new Dictionary<string, EnemyController>();
        private readonly List<string> _retiredActors = new List<string>(24);
        private readonly List<SimEvent> _stepEvents = new List<SimEvent>(24);
        private readonly struct EnemyPhysicsScope : System.IDisposable
        {
            private readonly Dictionary<string, EnemyController> _enemies;
            public EnemyPhysicsScope(Dictionary<string, EnemyController> enemies, bool synchronize = true)
            {
                _enemies = enemies;
                foreach (var enemy in _enemies.Values) if (enemy) enemy.BeginPhysicsPose();
                if (synchronize) Physics.SyncTransforms();
            }
            public void Dispose()
            {
                foreach (var enemy in _enemies.Values) if (enemy) enemy.EndPhysicsPose();
            }
        }
        private readonly List<XRInputSubsystem> _inputSubsystems = new List<XRInputSubsystem>(2);
        private readonly RaycastHit[] _rayHits = new RaycastHit[128];
        private readonly Collider[] _overlaps = new Collider[128];
        private HandInput _rightInput;
        private HandInput _leftInput;
        private OculusTouchControllerProfile.OculusTouchController _rightAimDevice;
        private bool _aimDeviceDirty = true;
        private bool _hasFocus = true;
        private bool _applicationPaused;
        private bool _quitting;
        private bool _xrObserved;
        private bool _snapLatched = true;
        private bool _weaponLatched = true;
        private bool _reticleLatched = true;
        private bool _cheatLatched = true;
        public MenuPage CurrentMenuPage { get; private set; } = MenuPage.Home;
        public int MenuCursor { get; private set; }
        public int CheatCursor { get; private set; }
        public bool HasCompletedCampaignCheckpoint => HasCheckpoint && _checkpointWon && Sim != null && Sim.CompletedCampaign;
        public int MenuOptionCount
        {
            get
            {
                switch (CurrentMenuPage)
                {
                    case MenuPage.Missions: return 2;
                    case MenuPage.Settings: return 5;
                    case MenuPage.Assist: return 6;
                    case MenuPage.Controls: return 1;
                    case MenuPage.ConfirmNewCampaign: return 2;
                    case MenuPage.ConfirmSwitchMission: return 2;
                    default: return 5;
                }
            }
        }
        public GameDifficulty Difficulty { get; private set; } = GameDifficulty.Standard;
        public float MasterVolume { get; private set; } = 1f;
        private bool _selectionChanged;
        private bool _missionEntered;
        private float _secondaryDownAt = -1f;
        private bool _secondaryLongUsed;
        private float _nextSubsystemRefresh;
        private string _safetyReason = string.Empty;
        private Transform _cameraLensPoint;
        private Vector3 _smgOffset;
        private Vector3 _cameraOffset;
        private Vector3 _smgForward = Vector3.back;
        private Vector3 _cameraForward = Vector3.back;
        private Quaternion _smgRotation = Quaternion.identity;
        private Quaternion _cameraRotation = Quaternion.identity;
        private Quaternion _initialRigRotation = Quaternion.identity;
        private ShanghaiWeaponVisuals _weaponVisuals;
        private ShanghaiCombatEffects _effects;
        private ShanghaiCampaignWorld _world;
        private CampaignTarget[] _targets = new CampaignTarget[0];
        private string _checkpointJson;
        private bool _checkpointWon;
        private GamePhase _lastPhase;
        private readonly Vector3[] _shotPath = new Vector3[81];
        private readonly Vector3[] _warningPath = new Vector3[81];
        private readonly Vector3[] _leftThrowPath = new Vector3[81];
        private readonly List<HandMotion> _leftMotion = new List<HandMotion>(8);
        private bool _rifleAdsActive;
        private bool _leftGrenadeHeld;
        private Pose _leftGrenadePose;
        private Vector3 _leftGrenadeVelocity;
        private ShotSolution _leftGrenadeShot;
        private int _lastAimPreviewFrame = -1;
        private Pose _lastAimPreviewPose;
        private EquipmentType _lastAimPreviewEquipment;

        // Batch 3: 3D spatial battlefield audio. ShanghaiSpatialAudio owns its source/clip pool;
        // it is ticked with unscaled time so distance attenuation keeps running during slow-mo.
        private ShanghaiSpatialAudio _spatialAudio;

        // Cinematic Hasegawa duel-draw slow motion. Time.timeScale is altered ONLY while the
        // strict ownership guard in TickDuelSlowMo passes, and every exit path restores it to
        // 1f immediately, so automated QA's accelerated time (e.g. 10x/30x) is never touched.
        private const float DuelSlowMoScale = .55f;
        private const float DuelSlowMoMaxSeconds = 1.1f;   // unscaled budget per live draw cycle
        private const float DuelSlowMoRampSeconds = .16f;  // eased dip-in so the window reads as cinema
        private bool _duelSlowMo;            // this controller currently owns the altered time scale
        private bool _duelDrawWindowOpen;    // Hasegawa's live draw window state last frame
        private float _duelSlowMoBudget;      // remaining unscaled seconds of slow motion
        private float _duelSlowMoElapsed;     // unscaled seconds since this window engaged

        // First-person weapon feel: a zero-GC recoil spring plus a smooth reload tilt.
        // Render-only state - it is applied after ResolveShot/ActiveMuzzlePoint so the
        // aim raycast origin/direction always stay laser-accurate.
        private float _recoilKick;           // metres of backward stock travel
        private float _recoilPitch;          // degrees, negative = muzzle rise
        private float _recoilRoll;           // degrees of wrist roll
        private float _recoilVelocity;       // spring velocity driving _recoilKick
        private int _recoilRollSign = 1;     // alternates the Thompson's side kick
        private bool _twoHandStabilized;     // left hand bracing a two-handed weapon foregrip
        private Quaternion _stabilizedAimRot = Quaternion.identity;
        private bool _hasStabilizedAim;
        private int _stabilizedFrame = -1;
        private readonly ShanghaiNavGrid _navGrid = new ShanghaiNavGrid();
        private Vector3 _lastHeadPos;
        private bool _hasLastHeadPos;
        private float _headDodgeSpeed;
        private int _enemyFireSeed = 1937;
        public bool IsTwoHandStabilized => _twoHandStabilized;
        private readonly List<XRDisplaySubsystem> _displaySubsystems = new List<XRDisplaySubsystem>();
        private float _reloadTilt;           // degrees of inward roll while reloading
        private float _reloadDip;            // metres of downward dip while reloading
        private float _reloadHapticAt = -1f; // second tap of the reload-complete double tick
        private const float RecoilKickStiffness = 330f;
        private const float RecoilKickDamping = 25f;
        private const float RecoilImpulseGain = 23f;
        private const float RecoilAngleDecay = 13f;
        private const float MaxRecoilPitch = 16f;
        private const float MaxRecoilRoll = 8f;
        private const float ReloadTiltTarget = 28f;
        private const float ReloadDipTarget = .045f;
        private const float ReloadCantRatio = .22f; // upward muzzle cant proportional to tilt
        private readonly List<string> _blastVisible = new List<string>(40);
        private readonly Projectile[] _projectiles = new Projectile[ShanghaiCombatEffects.ProjectileCapacity];
        private readonly PendingBlast[] _pendingBlasts = new PendingBlast[8];
        private bool _inExplosion;
        private struct PendingBlast
        {
            public bool Active;
            public float Delay;
            public Vector3 Center;
            public float Radius;
            public int Damage;
            public bool CarBlast;
        }
        private const float ProjectileStep = 0.04f;
        private const float ShotRange = 75f;
        private const float LeftThrowSpeedLimit = 12f;
        private static readonly Vector3 LeftReleaseOffset = new Vector3(0f, .03f, .18f);
        private static string ReticleScaleKey => ShanghaiVRPreferences.ReticleScaleKey;
        private static string ReticleVisibleKey => ShanghaiVRPreferences.ReticleVisibleKey;
        private static string CheckpointKey => ShanghaiVRPreferences.CampaignKey;

        private struct HandMotion
        {
            public Vector3 Position;
            public float Time;
        }

        private struct ShotSolution
        {
            public Ray Ray;
            public Vector3 Point;
            public Vector3 Normal;
            public RaycastHit Hit;
            public bool HasHit;
            public bool Blocked;
            public bool ObserverBlocked;
            public int ProjectileIndex;
            public int PathCount;
        }

        private struct Projectile
        {
            public bool Active;
            public bool Hostile;
            public bool Rocket;
            public bool Shuriken;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Travelled;
            public float Accumulator;
            public float Radius;
            public int Damage;
            public string ShooterId;
            public Transform Shooter;
        }

        private void OnEnable()
        {
            InputSystem.onDeviceChange += OnInputDeviceChange;
            InputDevices.deviceDisconnected += OnXRDeviceDisconnected;
            Application.onBeforeRender += UpdateHandheldPose;
            _aimDeviceDirty = true;
            InvalidateInputs();
        }

        private void OnDisable()
        {
            InputSystem.onDeviceChange -= OnInputDeviceChange;
            InputDevices.deviceDisconnected -= OnXRDeviceDisconnected;
            Application.onBeforeRender -= UpdateHandheldPose;
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            ClearDuelSlowMo();
            _spatialAudio?.StopAll();
            if (!_quitting) PauseForSafety("手柄输入已停用。");
        }

        private void OnApplicationQuit()
        {
            SaveCheckpoint();
            _quitting = true;
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            ClearDuelSlowMo();
        }

        private void OnDestroy()
        {
            _rifleAdsActive = false;
            _weaponVisuals?.Dispose();
            _effects?.Dispose();
            ClearDuelSlowMo();
            _spatialAudio?.Dispose();
            _spatialAudio = null;
            if (RouteEncounter != null)
            {
                RouteEncounter.gameObject.SetActive(false);
                Destroy(RouteEncounter.gameObject);
            }
        }

        private void Start()
        {
            Sim = new GameSimulation();
            Sim.PathStepper = (e, dest, step) => _navGrid.StepAgent(e, dest, step, Sim.Enemies, Sim.Elapsed);
            Sim.CoverResolver = (idx, fallback) => _navGrid.ResolveCover(idx, fallback);
            if (XROrigin != null) _initialRigRotation = XROrigin.rotation;
            _hasFocus = Application.isFocused;
            RefreshTrackingSubsystems();
            if (PlayerMuzzlePoint == null && SmgModel != null)
                PlayerMuzzlePoint = FindAnchor(SmgModel.transform, "MuzzlePoint");
            if (FoldingCameraModel != null)
                _cameraLensPoint = FindAnchor(FoldingCameraModel.transform, "LensPoint");
            CacheModelPose(SmgModel, PlayerMuzzlePoint, out _smgOffset, out _smgRotation, out _smgForward);
            CacheModelPose(FoldingCameraModel, _cameraLensPoint, out _cameraOffset, out _cameraRotation, out _cameraForward);
            ReticleScale = Mathf.Clamp(PlayerPrefs.GetFloat(ReticleScaleKey, 1f), .7f, 1.6f);
            ReticleVisible = PlayerPrefs.GetInt(ReticleVisibleKey, 1) != 0;
            Difficulty = (GameDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(ShanghaiVRPreferences.DifficultyKey, (int)GameDifficulty.Standard), 0, 2);
            Sim.Difficulty = Difficulty;
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(ShanghaiVRPreferences.MasterVolumeKey, 1f));
            AudioListener.volume = MasterVolume;
            ShanghaiEnemyVisuals.VehiclesKitTemplate = VehiclesKit;
            _weaponVisuals = new ShanghaiWeaponVisuals(RightController != null ? RightController : transform,
                SmgModel, PlayerMuzzlePoint, FoldingCameraModel, _cameraLensPoint, LeftController, WeaponsKit);
            _weaponVisuals.ScopeHead = HeadCamera;
            _effects = new ShanghaiCombatEffects();
            _spatialAudio = new ShanghaiSpatialAudio();
            _world = FindObjectOfType<ShanghaiCampaignWorld>();
            RouteEncounter = new GameObject("Active route encounters").AddComponent<ShanghaiRouteEncounter>();
            RouteEncounter.Initialize(this, _world);
            LoadCheckpoint();
            MoveToCurrentStage();
            SpawnStageEnemies();
            RefreshSafety();
            SyncEquipmentVisuals();
            _lastPhase = Sim.Phase;
        }

        private void Update()
        {
            if (Sim == null) return;
            if (HeadCamera != null)
            {
                Vector3 hp = HeadCamera.position;
                float udt = Mathf.Max(0.001f, Time.unscaledDeltaTime);
                float instSpeed = _hasLastHeadPos ? (hp - _lastHeadPos).magnitude / udt : 0f;
                _headDodgeSpeed = Mathf.Lerp(_headDodgeSpeed, Mathf.Min(instSpeed, 4f), Mathf.Clamp01(udt * 10f));
                _lastHeadPos = hp;
                _hasLastHeadPos = true;
            }
            _spatialAudio?.Tick(Time.unscaledDeltaTime, SafetyPaused || Sim.Phase != GamePhase.Playing);
            if (Time.unscaledTime >= _nextSubsystemRefresh) RefreshTrackingSubsystems();
            PollOpenXRInputs();

            // Simulation owns combat time and animation freezing; never step an unsafe session.
            List<SimEvent> events = null;
            if (!SafetyPaused && (Sim.Phase == GamePhase.Transition ||
                Sim.Phase == GamePhase.Playing && (RouteEncounter == null || !RouteEncounter.Transitioning)))
            {
                if (Sim.Phase == GamePhase.Playing) UpdateEnemyLineOfSight();
                events = Sim.Step(Time.deltaTime, _stepEvents);
                foreach (var ev in events)
                {
                    if (ev.Kind == "spawn")
                    {
                        CreateEnemyActor(ev.EnemyId);
                        continue;
                    }
                    if (ev.Kind == "route")
                    {
                        SpawnStageEnemies();
                        MoveToCurrentStage();
                        SyncEquipmentVisuals();
                        InvalidateInputs();
                        continue;
                    }
                    if (ev.Kind == "reloaded")
                    {
                        OnReloadCompleted();
                        continue;
                    }
                    if (ev.Kind != "stage") continue;
                    MoveToCurrentStage();
                    SpawnStageEnemies();
                    SyncEquipmentVisuals();
                    InvalidateInputs();
                    SelectedMission = Sim.StageIndex;
                    SaveCheckpoint();
                }
            }
            RouteEncounter?.Tick(Time.deltaTime);

            bool paused = SafetyPaused || Sim.Phase == GamePhase.Paused ||
                Sim.Phase == GamePhase.Ready || Sim.Phase == GamePhase.Lost ||
                RouteEncounter != null && RouteEncounter.Transitioning;
            foreach (var ctrl in _enemyControllers.Values)
                ctrl.Sync(Time.deltaTime, paused);
            TickDuelSlowMo();

            if (events != null && events.Count > 0)
            {
                Physics.SyncTransforms();
                foreach (var ev in events)
                {
                    if (ev.Kind == "enemy-fire") HandleEnemyFire(ev);
                    else if (ev.Kind == "enemy-grenade" || ev.Kind == "enemy-rocket") LaunchEnemyProjectile(ev);
                    else if (ev.Kind == "enemy-melee") HandleEnemyMelee(ev);
                }
            }
            _retiredActors.Clear();
            foreach (var pair in _enemyControllers)
                if (!pair.Value || pair.Value.State.Removed && !pair.Value.gameObject.activeSelf)
                    _retiredActors.Add(pair.Key);
            foreach (var id in _retiredActors)
            {
                if (_enemyControllers.TryGetValue(id, out var actor) && actor) Destroy(actor.gameObject);
                _enemyControllers.Remove(id);
            }
            if (!SafetyPaused && Sim.Phase == GamePhase.Playing &&
                (RouteEncounter == null || !RouteEncounter.Transitioning))
            {
                TickProjectiles(Mathf.Clamp(Time.deltaTime, 0f, 0.05f));
                _effects?.Tick(Time.deltaTime);
            }
            if (Sim.Phase != _lastPhase)
            {
                if (Sim.Phase != GamePhase.Playing)
                {
                    ClearCombat(Sim.Phase != GamePhase.Paused);
                    ClearDuelSlowMo(); // death/win/any phase exit never inherits slowed time
                }
                if (Sim.Phase == GamePhase.Lost || Sim.Phase == GamePhase.Won || Sim.Phase == GamePhase.Transition)
                    SaveCheckpoint();
                _lastPhase = Sim.Phase;
            }
            TickWeaponFeel(Time.deltaTime, Time.unscaledDeltaTime);
        }

        private void LateUpdate() => UpdateHandheldPose();

        private void OnApplicationFocus(bool focused)
        {
            _hasFocus = focused;
            if (!focused) PauseForSafety("游戏已失去焦点，请返回游戏。");
            else RefreshSafety();
        }

        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            if (paused) PauseForSafety("游戏已进入后台，请返回游戏。");
            else RefreshSafety();
        }

        private void OnInputDeviceChange(SystemInputDevice device, InputDeviceChange change)
        {
            _aimDeviceDirty = true;
            if (device == _rightAimDevice &&
                (change == InputDeviceChange.Disconnected || change == InputDeviceChange.Removed ||
                 change == InputDeviceChange.Disabled))
                PauseForSafety("右手柄已断开，请重新连接。");
        }

        private void OnXRDeviceDisconnected(InputDevice device)
        {
            _aimDeviceDirty = true;
            if (_rightInput.Device.Equals(device) || _leftInput.Device.Equals(device) ||
                (device.characteristics & InputDeviceCharacteristics.HeadMounted) != 0)
                PauseForSafety("头显或手柄已断开，请恢复追踪。");
        }

        public void ResetMenuState()
        {
            CurrentMenuPage = MenuPage.Home;
            MenuCursor = 0;
            CheatCursor = 0;
        }

        public void OpenMenuPage(MenuPage page)
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused)) return;
            if (page == MenuPage.Assist && Sim.Phase != GamePhase.Paused) page = MenuPage.Home;
            if (page == MenuPage.ConfirmNewCampaign && Sim.Phase != GamePhase.Ready) page = MenuPage.Home;
            if (page == MenuPage.ConfirmSwitchMission &&
                (Sim.Phase != GamePhase.Paused || SelectedMission < 0 ||
                 SelectedMission >= GameSimulation.Stages.Length || SelectedMission > Sim.UnlockedStage))
                page = MenuPage.Home;
            CurrentMenuPage = page;
            MenuCursor = 0;
            CheatCursor = 0;
            if (page == MenuPage.ConfirmSwitchMission) InvalidateInputs();
            GetComponent<ShanghaiVRHud>()?.RefreshNow();
        }

        public void MoveMenuCursor(int direction)
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused) ||
                direction == 0 || !RefreshSafety()) return;
            int count = Mathf.Max(1, MenuOptionCount);
            if (count <= 1) return;
            int step = direction > 0 ? 1 : -1;
            int next = (MenuCursor + step + count) % count;
            if (next == MenuCursor) return;
            MenuCursor = next;
            CheatCursor = CurrentMenuPage == MenuPage.Assist ? Mathf.Clamp(MenuCursor, 0, 4) : 0;
            if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
            var hud = GetComponent<ShanghaiVRHud>();
            hud?.PlayMenuMove();
            hud?.RefreshNow();
        }

        public void ConfirmMenuSelection()
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused) || !RefreshSafety()) return;
            var hud = GetComponent<ShanghaiVRHud>();
            switch (CurrentMenuPage)
            {
                case MenuPage.Home:
                    if (Sim.Phase == GamePhase.Ready)
                    {
                        switch (MenuCursor)
                        {
                            case 0:
                                if (HasCheckpoint) ContinueCampaign();
                                else StartNewCampaign();
                                if (!SafetyPaused && (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Won))
                                    SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                                return;
                            case 1: OpenMenuPage(MenuPage.Missions); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 2: OpenMenuPage(MenuPage.Settings); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 3: OpenMenuPage(MenuPage.ConfirmNewCampaign); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 4: OpenMenuPage(MenuPage.Controls); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                        }
                    }
                    else
                    {
                        switch (MenuCursor)
                        {
                            case 0:
                                TogglePause();
                                if (!SafetyPaused && Sim.Phase == GamePhase.Playing)
                                {
                                    SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                                    hud?.PlayConfirm();
                                }
                                return;
                            case 1: OpenMenuPage(MenuPage.Missions); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 2: OpenMenuPage(MenuPage.Settings); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 3: OpenMenuPage(MenuPage.Assist); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                            case 4: OpenMenuPage(MenuPage.Controls); if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f); hud?.PlayConfirm(); return;
                        }
                    }
                    return;
                case MenuPage.Missions:
                    if (MenuCursor == 0)
                    {
                        if (SelectedMission < 0 || SelectedMission >= GameSimulation.Stages.Length ||
                            SelectedMission > Sim.UnlockedStage)
                            return;
                        if (Sim.Phase == GamePhase.Paused)
                        {
                            OpenMenuPage(MenuPage.ConfirmSwitchMission);
                            if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                            hud?.PlayConfirm();
                            return;
                        }
                        StartSelectedMission();
                        if (!SafetyPaused && Sim.Phase == GamePhase.Playing)
                            SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                    }
                    else
                    {
                        OpenMenuPage(MenuPage.Home);
                        if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                        hud?.PlayMenuBack();
                    }
                    return;
                case MenuPage.Settings:
                    switch (MenuCursor)
                    {
                        case 0: CycleDifficulty(); break;
                        case 1: CycleMasterVolume(); break;
                        case 2: ToggleReticle(); break;
                        case 3:
                            if (ReticleScale >= 1.59f)
                                for (int s = 0; s < 6; s++) AdjustReticleSize(-1);
                            else AdjustReticleSize(1);
                            break;
                        default:
                            OpenMenuPage(MenuPage.Home);
                            if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                            hud?.PlayMenuBack();
                            return;
                    }
                    if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.25f, 0.04f);
                    hud?.PlayConfirm();
                    hud?.RefreshNow();
                    return;
                case MenuPage.Assist:
                    if (MenuCursor >= 0 && MenuCursor < 5) ExecuteCheat(MenuCursor);
                    else
                    {
                        OpenMenuPage(MenuPage.Home);
                        if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                        hud?.PlayMenuBack();
                    }
                    return;
                case MenuPage.Controls:
                    OpenMenuPage(MenuPage.Home);
                    if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                    hud?.PlayMenuBack();
                    return;
                case MenuPage.ConfirmNewCampaign:
                    if (MenuCursor == 1)
                    {
                        StartNewCampaign();
                        if (!SafetyPaused && Sim.Phase == GamePhase.Playing)
                            SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                    }
                    else
                    {
                        OpenMenuPage(MenuPage.Home);
                        if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                        hud?.PlayMenuBack();
                    }
                    return;
                case MenuPage.ConfirmSwitchMission:
                    if (MenuCursor == 1)
                    {
                        if (SelectedMission < 0 || SelectedMission >= GameSimulation.Stages.Length ||
                            SelectedMission > Sim.UnlockedStage)
                            return;
                        StartSelectedMission();
                        if (!SafetyPaused && Sim.Phase == GamePhase.Playing)
                            SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                    }
                    else
                    {
                        OpenMenuPage(MenuPage.Missions);
                        if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                        hud?.PlayMenuBack();
                    }
                    return;
            }
        }

        public void StartGame()
        {
            if (Sim == null || Sim.Phase != GamePhase.Ready) return;
            if (HasCheckpoint && !_selectionChanged) ContinueCampaign();
            else StartSelectedMission();
        }

        public void RestartGame()
        {
            if (Sim == null) return;
            if (Sim.Phase == GamePhase.Won) StartNewCampaign();
            else RetryCurrentBeat();
        }

        public void SelectMission(int direction)
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused) ||
                direction == 0 || CurrentMenuPage == MenuPage.ConfirmSwitchMission || !RefreshSafety()) return;
            int prevMission = SelectedMission;
            MenuPage prevPage = CurrentMenuPage;
            int maximum = Mathf.Clamp(Sim.UnlockedStage, 0, GameSimulation.Stages.Length - 1);
            SelectedMission = Mathf.Clamp(SelectedMission + (direction > 0 ? 1 : -1), 0, maximum);
            bool changedMission = SelectedMission != prevMission;
            if (changedMission) _selectionChanged = true;
            if (CurrentMenuPage != MenuPage.Missions)
            {
                CurrentMenuPage = MenuPage.Missions;
                MenuCursor = 0;
                CheatCursor = 0;
            }
            if (changedMission || CurrentMenuPage != prevPage)
            {
                if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                var hud = GetComponent<ShanghaiVRHud>();
                hud?.PlayMenuMove();
                hud?.RefreshNow();
            }
        }

        public void ToggleLegacyCamera()
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused) ||
                !RefreshSafety()) return;
            Sim.LegacyCameraEnabled = !Sim.LegacyCameraEnabled;
            InvalidateInputs();
        }

        public void StartSelectedMission()
        {
            if (Sim == null || !RefreshSafety() ||
                (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused)) return;
            if (SelectedMission < 0 || SelectedMission >= GameSimulation.Stages.Length ||
                SelectedMission > Sim.UnlockedStage)
                return;
            Sim.StartMission(SelectedMission);
            EnterMission();
        }

        public void StartNewCampaign()
        {
            if (Sim == null || !RefreshSafety()) return;
            Sim.Reset();
            Sim.StartMission(0);
            EnterMission();
        }

        public void ContinueCampaign()
        {
            if (Sim == null || !RefreshSafety()) return;
            if (!HasCheckpoint || !RestoreSavedCheckpoint(_checkpointJson))
            {
                StartSelectedMission();
                return;
            }
            SelectedMission = Sim.StageIndex;
            ResetMenuState();
            if (_checkpointWon && Sim.CompletedCampaign)
            {
                Sim.Phase = GamePhase.Won;
                SafetyPaused = false;
                InvalidateInputs();
                MoveToCurrentStage();
                SpawnStageEnemies();
                SyncEquipmentVisuals();
                return;
            }
            Sim.StartGame();
            EnterMission();
        }

        public void RetryCurrentMission()
        {
            if (Sim == null || !RefreshSafety()) return;
            Sim.RetryMission();
            EnterMission();
        }

        public void RetryCurrentBeat()
        {
            if (Sim == null || !RefreshSafety()) return;
            Sim.RetryCurrentBeat();
            EnterMission();
        }

        public void ExecuteCheat(int index)
        {
            if (Sim == null || Sim.Phase != GamePhase.Paused || !RefreshSafety()) return;
            bool changed = false;
            switch (index)
            {
                case 0:
                    Sim.CheatGodMode = !Sim.CheatGodMode;
                    changed = true;
                    break;
                case 1:
                    Sim.CheatNoReload = !Sim.CheatNoReload;
                    if (Sim.CheatNoReload)
                    {
                        Sim.CheatGrantGrenades();
                        if (Sim.Equipment != EquipmentType.Camera)
                        {
                            Sim.Ammo = Mathf.Max(1, Sim.CurrentWeapon.Capacity);
                            Sim.ReloadLeft = 0f;
                        }
                    }
                    changed = true;
                    break;
                case 2:
                    Sim.CheatUnlockAllWeapons();
                    SyncEquipmentVisuals();
                    changed = true;
                    break;
                case 3:
                    if (Sim.CheatSkipBeat())
                    {
                        EnterMission();
                        changed = true;
                    }
                    break;
                case 4:
                    if (Sim.CheatSkipStage())
                    {
                        EnterMission();
                        changed = true;
                    }
                    break;
                case 5:
                    ToggleReticle();
                    changed = true;
                    break;
                case 6:
                    CycleDifficulty();
                    changed = true;
                    break;
                case 7:
                    CycleMasterVolume();
                    changed = true;
                    break;
            }
            if (changed)
            {
                SendHaptics(_rightInput.Device, 0.35f, 0.05f);
                var hud = GetComponent<ShanghaiVRHud>();
                hud?.PlayConfirm();
                hud?.RefreshNow();
            }
        }

        private void EnterMission()
        {
            _missionEntered = true;
            _selectionChanged = false;
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            SelectedMission = Sim.StageIndex;
            ResetMenuState();
            SafetyPaused = false;
            InvalidateInputs();
            if (XROrigin != null) XROrigin.rotation = _initialRigRotation;
            MoveToCurrentStage();
            SpawnStageEnemies();
            SyncEquipmentVisuals();
            SaveCheckpoint();
            _lastPhase = Sim.Phase;
        }

        public void TogglePause()
        {
            if (Sim == null) return;
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            bool safe = RefreshSafety();
            if (Sim.Phase == GamePhase.Paused)
            {
                if (!safe) return;
                SafetyPaused = false;
                ResetMenuState();
                Sim.TogglePause();
                if (Sim.Phase == GamePhase.Playing && Sim.Equipment == EquipmentType.Camera && !Sim.LegacyCameraEnabled)
                    Sim.Equip(EquipmentType.Pistol);
            }
            else if (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Transition)
            {
                if (!safe) return;
                ResetMenuState();
                Sim.TogglePause();
            }
            InvalidateInputs();
            if (Sim.Phase == GamePhase.Paused)
            {
                ClearDuelSlowMo();
                _spatialAudio?.StopAll();
                ClearCombat(false);
                SaveCheckpoint();
                foreach (var ctrl in _enemyControllers.Values) ctrl.Sync(0f, true);
            }
        }

        public void QuitGame()
        {
            if (Sim == null) return;
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            int checkpointStage = Sim.CreateCheckpoint().StageIndex;
            SaveCheckpoint();
            Sim.Phase = GamePhase.Ready;
            SelectedMission = checkpointStage;
            _selectionChanged = false;
            ResetMenuState();
            ClearDuelSlowMo();
            _spatialAudio?.StopAll();
            ClearCombat(true);
            SafetyPaused = !RefreshSafety();
            InvalidateInputs();
            SyncEquipmentVisuals();
            foreach (var ctrl in _enemyControllers.Values) ctrl.Sync(0f, true);
            GetComponent<ShanghaiVRHud>()?.RefreshNow();
        }

        public void SaveCheckpoint()
        {
            if (Sim == null || (!_missionEntered && !HasCheckpoint)) return;
            // Browsing the menu must never replace the last entered mission with its selection.
            if (Sim.Phase == GamePhase.Ready && HasCheckpoint) return;
            try
            {
                string json = JsonUtility.ToJson(Sim.CreateCheckpoint());
                bool won = Sim.Phase == GamePhase.Won;
                if (HasCheckpoint)
                {
                    PlayerPrefs.SetString(CheckpointKey + ".backup", _checkpointJson);
                    PlayerPrefs.SetInt(CheckpointKey + ".backup.won", _checkpointWon ? 1 : 0);
                }
                PlayerPrefs.SetString(CheckpointKey, json);
                PlayerPrefs.SetInt(CheckpointKey + ".won", won ? 1 : 0);
                PlayerPrefs.Save();
                _checkpointJson = json;
                _checkpointWon = won;
            }
            catch (System.Exception)
            {
                Debug.LogWarning("Campaign checkpoint could not be saved.");
            }
        }

        private void LoadCheckpoint()
        {
            try
            {
                string key = CheckpointKey;
                string json = PlayerPrefs.GetString(key, string.Empty);
                if (!RestoreSavedCheckpoint(json))
                {
                    key += ".backup";
                    json = PlayerPrefs.GetString(key, string.Empty);
                    if (!RestoreSavedCheckpoint(json)) return;
                }
                _checkpointJson = JsonUtility.ToJson(Sim.CreateCheckpoint());
                _checkpointWon = PlayerPrefs.GetInt(key + ".won", 0) == 1 &&
                    Sim.CompletedCampaign && Sim.StageIndex == GameSimulation.Stages.Length - 1;
                SelectedMission = Sim.StageIndex;
                Sim.Phase = GamePhase.Ready;
            }
            catch (System.Exception)
            {
                Debug.LogWarning("Invalid campaign checkpoint ignored.");
            }
        }

        private bool RestoreSavedCheckpoint(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 32768) return false;
            try
            {
                var checkpoint = JsonUtility.FromJson<CampaignCheckpoint>(json);
                var candidate = new GameSimulation();
                if (checkpoint == null || !candidate.RestoreCheckpoint(checkpoint)) return false;
                candidate.LegacyCameraEnabled = LegacyCameraEnabled;
                candidate.Difficulty = Difficulty;
                candidate.PathStepper = Sim != null ? Sim.PathStepper : null;
                candidate.CoverResolver = Sim != null ? Sim.CoverResolver : null;
                Sim = candidate;
                return true;
            }
            catch (System.Exception) { return false; }
        }
        private void MoveToCurrentStage()
        {
            ClearCombat(true);
            ClearDuelSlowMo(); // a stage transfer always resumes at full speed
            if (XROrigin != null)
            {
                Vector3 reference = HeadCamera != null ? HeadCamera.position : XROrigin.position;
                XROrigin.position += new Vector3(-reference.x, 0f,
                    Sim.RouteZ - reference.z);
            }
            if (_world != null) _world.ActivateRoute(Sim.StageIndex, Sim.RouteIndex);
            _targets = _world != null && _world.Targets != null ? _world.Targets : System.Array.Empty<CampaignTarget>();
            _weaponVisuals?.MoveMount(Sim.RouteZ);
            RouteEncounter?.Enter(Sim, _missionEntered);
            Physics.SyncTransforms();
            _navGrid.Rebuild(Sim.RouteZ);
        }

        public void CycleDifficulty()
        {
            Difficulty = (GameDifficulty)(((int)Difficulty + 1) % 3);
            if (Sim != null) Sim.Difficulty = Difficulty;
            PlayerPrefs.SetInt(ShanghaiVRPreferences.DifficultyKey, (int)Difficulty);
            PlayerPrefs.Save();
        }

        public void CycleMasterVolume()
        {
            MasterVolume = MasterVolume > 0.85f ? 0.7f : MasterVolume > 0.55f ? 0.4f : MasterVolume > 0.1f ? 0f : 1f;
            AudioListener.volume = MasterVolume;
            PlayerPrefs.SetFloat(ShanghaiVRPreferences.MasterVolumeKey, MasterVolume);
            PlayerPrefs.Save();
        }

        private void SyncEquipmentVisuals()
        {
            bool visible = !_xrObserved || _rightInput.Tracked;
            if (_weaponVisuals != null) _weaponVisuals.SetEquipment(Sim.Equipment, visible);
        }

        private void SpawnStageEnemies()
        {
            foreach (var ctrl in _enemyControllers.Values)
            {
                ctrl.gameObject.SetActive(false);
                Destroy(ctrl.gameObject);
            }
            _enemyControllers.Clear();

        }

        public GameObject ResolveEnemyPrefab(EnemyState enemy)
        {
            if (enemy == null) return SoldierPrefab;
            if (enemy.Encounter == EnemyEncounter.BioSoldier || enemy.Encounter == EnemyEncounter.BioLeader)
                return BioSoldierPrefab != null ? BioSoldierPrefab : SoldierPrefab;
            if (enemy.Encounter == EnemyEncounter.Hattori || enemy.Encounter == EnemyEncounter.SwordMaster ||
                enemy.Encounter == EnemyEncounter.BladeOfficer)
                return BossSamuraiPrefab != null ? BossSamuraiPrefab : (RoninPrefab != null ? RoninPrefab : SoldierPrefab);
            if (enemy.Role == EnemyRole.Ronin)
                return RoninPrefab != null ? RoninPrefab : SoldierPrefab;
            if (enemy.Role == EnemyRole.Ninja)
                return NinjaPrefab != null ? NinjaPrefab : SoldierPrefab;
            if (enemy.Role == EnemyRole.MachineGunner)
                return MachineGunnerPrefab != null ? MachineGunnerPrefab : SoldierPrefab;
            if (enemy.Officer)
                return OfficerPrefab != null ? OfficerPrefab : SoldierPrefab;
            return SoldierPrefab;
        }

        private void CreateEnemyActor(string id)
        {
                if (_enemyControllers.ContainsKey(id)) return;
                var enemy = Sim.Enemies.Find(e => e.Id == id);
                if (enemy == null || !enemy.Active) return;
                GameObject prefab = ResolveEnemyPrefab(enemy);
                if (prefab == null) return;
                var go = Instantiate(prefab, enemy.Pos, Quaternion.identity);
                if (!go.TryGetComponent<EnemyController>(out var ctrl)) ctrl = go.AddComponent<EnemyController>();
                ctrl.Initialize(enemy);
                _enemyControllers[enemy.Id] = ctrl;
        }
    }
}
