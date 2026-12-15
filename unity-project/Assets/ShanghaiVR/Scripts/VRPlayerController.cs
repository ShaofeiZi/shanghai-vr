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
    /// <summary>
    /// Native OpenXR (PICO 4 Ultra) player controller:
    /// Right trigger = shoot / capture photo, A/X = start / restart / switch equipment,
    /// left trigger = reload, B/Y = pause / resume. Head and hands remain fully tracked.
    /// </summary>
    public class VRPlayerController : MonoBehaviour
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
        public int SelectedMission { get; private set; }
        public bool HasCheckpoint => !string.IsNullOrEmpty(_checkpointJson);
        public bool LegacyCameraEnabled => Sim != null && Sim.LegacyCameraEnabled;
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

        internal struct HandInput
        {
            public InputDevice Device;
            public bool Tracked;
            public bool Ready;
            public bool Trigger;
            public bool Grip;
            public bool GripSampleValid;
            public bool SecondarySampleLost;
            public bool Secondary;
            public bool PrimaryPressed;
            public bool SecondaryPressed;
            public bool TriggerPressed;
            public bool GripPressed;
            public bool GripReleased;
            public bool StickPressed;
            public Vector2 Stick;
            private bool _primary;
            private bool _secondary;
            private bool _trigger;
            private bool _grip;
            private bool _stickClick;

            public void Invalidate()
            {
                Ready = Trigger = Grip = Secondary = PrimaryPressed = SecondaryPressed = TriggerPressed =
                    GripPressed = GripReleased = StickPressed = false;
                GripSampleValid = SecondarySampleLost = false;
                _primary = _secondary = _trigger = _grip = _stickClick = false;
                Stick = Vector2.zero;
            }

            public void Sample(InputDevice device, bool tracked, bool readStick)
            {
                bool changed = !Device.Equals(device) || Tracked != tracked;
                Device = device;
                Tracked = tracked;
                if (changed || !tracked) Invalidate();
                if (!tracked) return;

                bool primary = ReadButton(device, CommonUsages.primaryButton);
                bool secondary = ReadButton(device, CommonUsages.secondaryButton);
                bool trigger = ReadButton(device, CommonUsages.triggerButton);
                bool gripValid = device.TryGetFeatureValue(CommonUsages.gripButton, out bool grip);
                bool stickClick = readStick && ReadButton(device, CommonUsages.primary2DAxisClick);
                // Some runtimes expose the analog trigger/grip without a click feature.
                if (device.TryGetFeatureValue(CommonUsages.trigger, out float amount))
                    trigger |= amount >= (_trigger ? 0.45f : 0.65f);
                if (device.TryGetFeatureValue(CommonUsages.grip, out float gripAmount))
                {
                    gripValid = true;
                    grip |= gripAmount >= (_grip ? 0.45f : 0.65f);
                }
                Vector2 stick = Vector2.zero;
                if (readStick) device.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick);
                SampleValues(primary, secondary, trigger, grip, stickClick, stick, gripValid);
            }

            // Same edge detector for actual XR samples and deterministic device-read failure tests.
            public void SampleValues(bool primary, bool secondary, bool trigger, bool grip,
                bool stickClick, Vector2 stick, bool gripValid)
            {
                PrimaryPressed = SecondaryPressed = TriggerPressed = GripPressed = GripReleased = StickPressed = false;
                SecondarySampleLost = false;
                if (!gripValid)
                {
                    bool heldSecondary = Secondary;
                    Invalidate();
                    SecondarySampleLost = heldSecondary;
                    return; // Unknown is not a release; require a fresh neutral sample before rearming.
                }
                GripSampleValid = true;
                if (!Ready)
                {
                    // Reconnected or resumed controls must first report a neutral sample.
                    if (!primary && !secondary && !trigger && !grip && !stickClick && stick.sqrMagnitude < 0.0625f)
                        Ready = true;
                    return;
                }

                PrimaryPressed = primary && !_primary;
                SecondaryPressed = secondary && !_secondary;
                Secondary = secondary;
                TriggerPressed = trigger && !_trigger;
                GripPressed = grip && !_grip;
                GripReleased = !grip && _grip;
                StickPressed = stickClick && !_stickClick;
                _primary = primary;
                _secondary = secondary;
                _trigger = Trigger = trigger;
                _grip = Grip = grip;
                _stickClick = stickClick;
                Stick = stick;
            }

            private static bool ReadButton(InputDevice device, InputFeatureUsage<bool> usage)
            {
                return device.TryGetFeatureValue(usage, out bool pressed) && pressed;
            }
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
            ClearDuelSlowMo();
            _spatialAudio?.StopAll();
            if (!_quitting) PauseForSafety("手柄输入已停用。");
        }

        private void OnApplicationQuit()
        {
            SaveCheckpoint();
            _quitting = true;
            ClearDuelSlowMo();
        }

        private void OnDestroy()
        {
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
            ShanghaiEnemyVisuals.VehiclesKitTemplate = VehiclesKit;
            _weaponVisuals = new ShanghaiWeaponVisuals(RightController != null ? RightController : transform,
                SmgModel, PlayerMuzzlePoint, FoldingCameraModel, _cameraLensPoint, LeftController, WeaponsKit);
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
            TickWeaponFeel(Time.deltaTime);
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
            else RetryCurrentMission();
        }

        public void SelectMission(int direction)
        {
            if (Sim == null || (Sim.Phase != GamePhase.Ready && Sim.Phase != GamePhase.Paused) || direction == 0) return;
            int maximum = Mathf.Clamp(Sim.UnlockedStage, 0, GameSimulation.Stages.Length - 1);
            SelectedMission = Mathf.Clamp(SelectedMission + (direction > 0 ? 1 : -1), 0, maximum);
            _selectionChanged = true;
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
            Sim.StartMission(Mathf.Clamp(SelectedMission, 0, Sim.UnlockedStage));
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

        private void EnterMission()
        {
            _missionEntered = true;
            _selectionChanged = false;
            SelectedMission = Sim.StageIndex;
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
            bool safe = RefreshSafety();
            if (Sim.Phase == GamePhase.Paused)
            {
                if (!safe) return;
                SafetyPaused = false;
                Sim.TogglePause();
                if (Sim.Phase == GamePhase.Playing && Sim.Equipment == EquipmentType.Camera && !Sim.LegacyCameraEnabled)
                    Sim.Equip(EquipmentType.Pistol);
            }
            else if (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Transition)
            {
                if (!safe) return;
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
            int checkpointStage = Sim.CreateCheckpoint().StageIndex;
            SaveCheckpoint();
            Sim.Phase = GamePhase.Ready;
            SelectedMission = checkpointStage;
            _selectionChanged = false;
            ClearDuelSlowMo();
            _spatialAudio?.StopAll();
            ClearCombat(true);
            SafetyPaused = !RefreshSafety();
            InvalidateInputs();
            SyncEquipmentVisuals();
            foreach (var ctrl in _enemyControllers.Values) ctrl.Sync(0f, true);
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
                Sim = candidate;
                return true;
            }
            catch (System.Exception) { return false; }
        }

        private void RefreshTrackingSubsystems()
        {
            _nextSubsystemRefresh = Time.unscaledTime + 1f;
            _inputSubsystems.Clear();
            SubsystemManager.GetInstances(_inputSubsystems);
            foreach (var input in _inputSubsystems)
            {
                if (input.running &&
                    (input.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0 &&
                    input.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor)
                    input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            }
        }

        private static bool IsTracked(InputDevice device)
        {
            const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
            return device.isValid &&
                device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked &&
                device.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state) &&
                (state & required) == required;
        }

        private bool RefreshSafety()
        {
            _safetyReason = GetSafetyReason();
            if (_safetyReason.Length == 0) return true;
            PauseForSafety(_safetyReason);
            return false;
        }

        private string GetSafetyReason()
        {
            if (!isActiveAndEnabled) return "手柄输入已停用。";
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            _xrObserved |= XRSettings.isDeviceActive || head.isValid || right.isValid || left.isValid;
            foreach (var input in _inputSubsystems) _xrObserved |= input.running;
#if UNITY_EDITOR
            // Allow non-XR PlayMode verification, but never bypass safety after XR connects.
            if (!_xrObserved) return string.Empty;
#endif
            if (_applicationPaused) return "游戏已进入后台，请返回游戏。";
            if (!_hasFocus) return "游戏已失去焦点，请返回游戏。";
            if (!XRSettings.isDeviceActive) return "正在等待头显就绪。";
            if (!OpenXRUtility.IsUserPresent ||
                (head.TryGetFeatureValue(CommonUsages.userPresence, out bool present) && !present))
                return "检测到头显摘下，请重新戴好。";
            if (!OpenXRUtility.IsSessionFocused) return "请关闭系统菜单并返回游戏。";
            if (XROrigin == null || HeadCamera == null || !IsTracked(head))
                return "头显追踪暂不可用，请检查周围光线。";
            if (RightController == null || !IsTracked(right)) return "右手柄追踪暂不可用，请重新连接。";
            if (LeftController == null || !IsTracked(left)) return "左手柄追踪暂不可用，请重新连接。";
            return string.Empty;
        }

        private void PauseForSafety(string reason)
        {
            bool alreadySafetyPaused = SafetyPaused;
            _safetyReason = reason;
            SafetyPaused = true;
            ClearDuelSlowMo();
            _spatialAudio?.StopAll();
            InvalidateInputs();
            if (Sim != null && (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Transition))
                Sim.TogglePause();
            // Background/disable callbacks may be the last Update opportunity.
            if (!alreadySafetyPaused)
            {
                ClearCombat(false);
                SaveCheckpoint();
                foreach (var ctrl in _enemyControllers.Values) ctrl.Sync(0f, true);
            }
        }

        private void InvalidateInputs()
        {
            _rightInput.Invalidate();
            _leftInput.Invalidate();
            _snapLatched = true;
            _weaponLatched = true;
            _reticleLatched = true;
            _secondaryDownAt = -1f;
            _secondaryLongUsed = false;
            _reloadHapticAt = -1f;
            CancelLeftGrenade();
        }

        private void PollOpenXRInputs()
        {
            var rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            var leftDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            bool rightTracked = IsTracked(rightDev);
            bool leftTracked = IsTracked(leftDev);
            if ((_rightInput.Tracked && !_rightInput.Device.Equals(rightDev)) ||
                (_leftInput.Tracked && !_leftInput.Device.Equals(leftDev)))
                PauseForSafety("手柄已重新连接，请先松开按键。");
            _rightInput.Sample(rightDev, rightTracked, true);
            _leftInput.Sample(leftDev, leftTracked, true);
            CancelInvalidLeftGripSample();
            if (!RefreshSafety())
            {
                SyncEquipmentVisuals();
                return;
            }
            SyncEquipmentVisuals();

            if (HandleSecondaryInput(_rightInput.Secondary || _leftInput.Secondary, Time.unscaledTime))
            {
                CancelLeftGrenade();
                return;
            }
            if (_rightInput.PrimaryPressed || _leftInput.PrimaryPressed)
            {
                if (Sim.Phase == GamePhase.Ready) StartGame();
                else if (Sim.Phase == GamePhase.Paused) StartSelectedMission();
                else if (Sim.Phase == GamePhase.Won || Sim.Phase == GamePhase.Lost) RestartGame();
                else if (Sim.Phase == GamePhase.Playing && !SafetyPaused)
                {
                    Sim.NextEquipment(1);
                    SyncEquipmentVisuals();
                    InvalidateInputs();
                }
                return;
            }
            AdjustReticleInput();
            if (Sim.Phase == GamePhase.Ready || Sim.Phase == GamePhase.Paused)
            {
                if (DispatchStickClick()) return;
                BrowseMissions();
                return;
            }
            if (SafetyPaused || Sim.Phase != GamePhase.Playing) return;
            DispatchStickClick();
            if (_leftInput.Ready)
                UpdateLeftGrenadeFromPose(new Pose(LeftController.position, LeftController.rotation),
                    _leftInput.Grip, _leftInput.GripPressed, _leftInput.GripReleased);
            SnapTurn();
            CycleWeaponStick();
            if (_leftInput.TriggerPressed) Sim.RequestReload();
            if (_rightInput.Trigger && (Sim.CurrentWeapon.Automatic || _rightInput.TriggerPressed))
                FireOrCapture(rightDev);
        }

        private void CancelInvalidLeftGripSample()
        {
            // A real disconnect is handled by RefreshSafety. Non-XR Editor fixtures have no hand device.
            if (_leftInput.Tracked && !_leftInput.GripSampleValid) CancelLeftGrenade();
            // Cancel only a gesture whose held B/Y state was invalidated, and only on that frame.
            // A grip loss on the other, non-participating hand must not suppress a valid B/Y release.
            if (_leftInput.SecondarySampleLost || _rightInput.SecondarySampleLost)
            {
                _secondaryDownAt = -1f;
                _secondaryLongUsed = false;
            }
        }

        private bool DispatchStickClick()
        {
            if (!_rightInput.StickPressed) return false;
            if (Sim.Phase == GamePhase.Ready || Sim.Phase == GamePhase.Paused)
            {
                ToggleLegacyCamera();
                return true;
            }
            if (!SafetyPaused && Sim.Phase == GamePhase.Playing) ToggleReticle();
            return false;
        }

        private bool HandleSecondaryInput(bool held, float now)
        {
            if (held)
            {
                if (_secondaryDownAt < 0f) _secondaryDownAt = now;
                if (!_secondaryLongUsed && now - _secondaryDownAt >= 1.2f)
                {
                    QuitGame();
                    _secondaryLongUsed = true;
                }
                return true;
            }
            bool shortPress = _secondaryDownAt >= 0f && !_secondaryLongUsed;
            _secondaryDownAt = -1f;
            _secondaryLongUsed = false;
            if (shortPress) TogglePause();
            return shortPress;
        }

        public void ToggleReticle()
        {
            ReticleVisible = !ReticleVisible;
            PlayerPrefs.SetInt(ReticleVisibleKey, ReticleVisible ? 1 : 0);
            PlayerPrefs.Save();
            UpdateAimPreview(new Pose(RightController.position, RightController.rotation));
        }

        public void AdjustReticleSize(int direction)
        {
            if (direction == 0) return;
            ReticleScale = Mathf.Clamp(Mathf.Round((ReticleScale + Mathf.Sign(direction) * .15f) * 100f) / 100f, .7f, 1.6f);
            PlayerPrefs.SetFloat(ReticleScaleKey, ReticleScale);
            PlayerPrefs.Save();
        }

        private void AdjustReticleInput()
        {
            if (!_rightInput.Ready) return;
            Vector2 stick = _rightInput.Stick;
            if (Mathf.Abs(stick.x) < .25f) _reticleLatched = false;
            if (_reticleLatched || Mathf.Abs(stick.x) < .7f || Mathf.Abs(stick.y) > .5f) return;
            AdjustReticleSize(stick.x > 0f ? 1 : -1);
            _reticleLatched = true;
        }

        private void SnapTurn()
        {
            if (!_leftInput.Ready || XROrigin == null || HeadCamera == null) return;
            Vector2 stick = _leftInput.Stick;
            if (Mathf.Abs(stick.x) < 0.25f) _snapLatched = false;
            if (_snapLatched || Mathf.Abs(stick.x) < 0.7f || Mathf.Abs(stick.y) > 0.5f) return;
            XROrigin.RotateAround(HeadCamera.position, Vector3.up, Mathf.Sign(stick.x) * 30f);
            // A rig rotation is not physical hand motion. Start a fresh release-velocity window.
            _leftMotion.Clear();
            if (_leftGrenadeHeld && LeftController != null)
            {
                _leftGrenadePose = new Pose(LeftController.position, LeftController.rotation);
                RecordLeftMotion(_leftGrenadePose, Time.unscaledTime);
                UpdateLeftGrenadePreview(_leftGrenadePose);
            }
            _snapLatched = true;
        }

        private void BrowseMissions()
        {
            if (!_leftInput.Ready) return;
            Vector2 stick = _leftInput.Stick;
            if (Mathf.Abs(stick.x) < 0.25f) _snapLatched = false;
            if (_snapLatched || Mathf.Abs(stick.x) < 0.7f || Mathf.Abs(stick.y) > 0.5f) return;
            SelectMission(stick.x > 0f ? 1 : -1);
            _snapLatched = true;
        }

        private void CycleWeaponStick()
        {
            if (!_rightInput.Ready) return;
            Vector2 stick = _rightInput.Stick;
            if (Mathf.Abs(stick.y) < 0.25f) _weaponLatched = false;
            if (_weaponLatched || Mathf.Abs(stick.y) < 0.7f || Mathf.Abs(stick.x) > 0.5f) return;
            Sim.NextEquipment(stick.y > 0f ? 1 : -1);
            _weaponLatched = true;
            _rightInput.Invalidate();
            SyncEquipmentVisuals();
        }

        private bool TryGetRightAim(out Pose aim)
        {
            aim = default;
            if (RightController == null || !IsTracked(InputDevices.GetDeviceAtXRNode(XRNode.RightHand))) return false;
            if (_aimDeviceDirty || (_rightAimDevice != null && !_rightAimDevice.added))
            {
                _rightAimDevice = UnityEngine.InputSystem.XR.XRController.rightHand
                    as OculusTouchControllerProfile.OculusTouchController;
                _aimDeviceDirty = false;
            }

            var pointer = _rightAimDevice != null && _rightAimDevice.enabled ? _rightAimDevice.pointer : null;
            if (pointer != null && pointer.isTracked.isPressed && (pointer.trackingState.ReadValue() & 3) == 3)
            {
                Vector3 position = pointer.position.ReadValue();
                Quaternion rotation = pointer.rotation.ReadValue();
                if (IsFinite(position) && IsValidRotation(rotation))
                {
                    Transform trackingSpace = RightController.parent;
                    aim = trackingSpace != null
                        ? new Pose(trackingSpace.TransformPoint(position), trackingSpace.rotation * rotation.normalized)
                        : new Pose(position, rotation.normalized);
                    return true;
                }
            }

            // Grip tracked-transform fallback never aims from the head or uses an untracked hand.
            aim = new Pose(RightController.position, RightController.rotation);
            return IsFinite(aim.position) && IsValidRotation(aim.rotation);
        }

        [BeforeRenderOrder(10000)]
        private void UpdateHandheldPose()
        {
            if (Sim == null) return;
            if (_leftGrenadeHeld && LeftController != null)
                _weaponVisuals?.ApplyLeftGrenadePose(new Pose(LeftController.position, LeftController.rotation), true);
            if (!TryGetRightAim(out Pose aim))
            {
#if UNITY_EDITOR
                // Desktop scene preview only: real transforms, no device injection and no firing dispatch.
                if (!_xrObserved && RightController != null)
                {
                    aim = new Pose(RightController.position, RightController.rotation);
                    UpdateAimPreviewCached(aim);
                    ApplyAimPose(aim, true);
                    return;
                }
#endif
                _effects?.Aim(Vector3.zero, Vector3.back, Vector3.zero, false, false, _shotPath, 0);
                return;
            }
            // Resolve the shot/reticle from the un-recoiled aim first, then layer the purely
            // visual recoil/reload offset onto the rendered weapon transforms afterwards.
            UpdateAimPreviewCached(aim);
            ApplyAimPose(aim, true);
        }

        private void UpdateAimPreviewCached(Pose aim)
        {
            if (Sim != null && (Sim.Phase != GamePhase.Playing || SafetyPaused))
            {
                _lastAimPreviewFrame = -1;
                UpdateAimPreview(aim);
                return;
            }
            if (_lastAimPreviewFrame == Time.frameCount && _lastAimPreviewEquipment == Sim.Equipment &&
                (aim.position - _lastAimPreviewPose.position).sqrMagnitude < .00000001f &&
                Quaternion.Angle(aim.rotation, _lastAimPreviewPose.rotation) < .01f) return;
            _lastAimPreviewFrame = Time.frameCount;
            _lastAimPreviewPose = aim;
            _lastAimPreviewEquipment = Sim.Equipment;
            UpdateAimPreview(aim);
        }

        private void ApplyAimPose(Pose aim, bool includeVisualKick = false)
        {
            // Raycast queries (ResolveShot/UpdateAimPreview) pass includeVisualKick:false so
            // ActiveMuzzlePoint and the shot ray stay laser-accurate. Only the rendered weapon
            // transforms (SmgModel, FoldingCameraModel, weapon visuals) ever receive the offsets.
            Pose visual = aim;
            if (includeVisualKick && Sim.Phase == GamePhase.Playing && !SafetyPaused &&
                (_recoilKick != 0f || _recoilPitch != 0f || _recoilRoll != 0f ||
                 _reloadTilt != 0f || _reloadDip != 0f))
            {
                visual.rotation = aim.rotation * Quaternion.Euler(
                    _recoilPitch - _reloadTilt * ReloadCantRatio, 0f, _recoilRoll + _reloadTilt);
                visual.position = aim.position + aim.rotation * new Vector3(0f, -_reloadDip, -_recoilKick);
            }
            ApplyModelPose(SmgModel, visual, _smgOffset, _smgRotation);
            ApplyModelPose(FoldingCameraModel, visual, _cameraOffset, _cameraRotation);
            _weaponVisuals?.ApplyPose(visual);
            if (ActiveMuzzlePoint != null) ActiveMuzzlePoint.rotation = visual.rotation;
        }

        private static void ApplyModelPose(GameObject model, Pose aim, Vector3 offset, Quaternion rotation)
        {
            if (model != null)
                model.transform.SetPositionAndRotation(aim.position + aim.rotation * offset, aim.rotation * rotation);
        }

        private void CacheModelPose(GameObject model, Transform marker, out Vector3 offset,
            out Quaternion rotation, out Vector3 forward)
        {
            offset = Vector3.zero;
            rotation = Quaternion.identity;
            forward = Vector3.back;
            if (model == null) return;
            Transform t = model.transform;
            if (marker != null && marker.IsChildOf(t))
            {
                Vector3 localMarker = t.InverseTransformPoint(marker.position);
                // These imported weapons have no oriented anchor; their barrel/lens axis is Z.
                if (Mathf.Abs(localMarker.z) > 0.001f) forward = Vector3.forward * Mathf.Sign(localMarker.z);
            }
            offset = RightController != null ? RightController.InverseTransformPoint(t.position) : t.localPosition;
            Quaternion initial = RightController != null
                ? Quaternion.Inverse(RightController.rotation) * t.rotation : t.localRotation;
            rotation = Quaternion.FromToRotation(initial * forward, Vector3.forward) * initial;
        }

        private static Transform FindAnchor(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                Transform found = FindAnchor(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
                !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
                !float.IsNaN(value.z) && !float.IsInfinity(value.z);
        }

        private static bool IsValidRotation(Quaternion value)
        {
            return IsFinite(new Vector3(value.x, value.y, value.z)) &&
                !float.IsNaN(value.w) && !float.IsInfinity(value.w) &&
                value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w > 0.5f;
        }

        // Pose-based dispatch is shared by native grip input and editor Physics QA. Cancellation is edge-safe:
        // only a release belonging to an active, uninterrupted hold can consume inventory and spawn a projectile.
        private void UpdateLeftGrenadeFromPose(Pose pose, bool grip, bool pressed, bool released)
        {
            if (Sim == null || !RefreshSafety() || SafetyPaused || Sim.Phase != GamePhase.Playing ||
                RouteEncounter != null && RouteEncounter.Transitioning ||
                !IsFinite(pose.position) || !IsValidRotation(pose.rotation))
            {
                CancelLeftGrenade();
                return;
            }
            if (pressed && Sim.Equipment != EquipmentType.Grenade && Sim.GrenadeCount > 0)
            {
                _leftGrenadeHeld = true;
                _leftMotion.Clear();
                SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), .12f, .035f);
            }
            if (!_leftGrenadeHeld) return;
            if (Sim.Equipment == EquipmentType.Grenade || Sim.GrenadeCount <= 0)
            {
                CancelLeftGrenade();
                return;
            }
            _leftGrenadePose = new Pose(pose.position, pose.rotation.normalized);
            RecordLeftMotion(_leftGrenadePose, Time.unscaledTime);
            UpdateLeftGrenadePreview(_leftGrenadePose);
            if (!released)
            {
                if (!grip) CancelLeftGrenade();
                return;
            }

            ShotSolution throwShot = _leftGrenadeShot;
            Vector3 velocity = _leftGrenadeVelocity;
            CancelLeftGrenade();
            if (throwShot.Blocked) return;
            int slot = FreeProjectileSlot();
            if (slot < 0 || !Sim.TryThrowGrenadeIndependent()) return;
            var grenade = GameSimulation.GetWeapon(EquipmentType.Grenade);
            SpawnProjectile(slot, throwShot.Ray.origin, velocity, false, false,
                grenade.BlastRadius, grenade.Damage, null, null);
            SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), .3f, .055f);
        }

        private void RecordLeftMotion(Pose pose, float now)
        {
            // Sample the actual release anchor so wrist rotation contributes to release velocity.
            Vector3 position = LeftReleasePoint(pose);
            if (_leftMotion.Count > 0 && now - _leftMotion[_leftMotion.Count - 1].Time < .0001f)
                _leftMotion[_leftMotion.Count - 1] = new HandMotion { Position = position, Time = now };
            else
                _leftMotion.Add(new HandMotion { Position = position, Time = now });
            while (_leftMotion.Count > 2 && now - _leftMotion[0].Time > .12f) _leftMotion.RemoveAt(0);
            if (_leftMotion.Count > 8) _leftMotion.RemoveAt(0);
            if (_leftMotion.Count < 2)
            {
                _leftGrenadeVelocity = LeftThrowVelocity(_leftGrenadePose, Vector3.zero);
                return;
            }
            var oldest = _leftMotion[0];
            var newest = _leftMotion[_leftMotion.Count - 1];
            float elapsed = Mathf.Max(.001f, newest.Time - oldest.Time);
            _leftGrenadeVelocity = LeftThrowVelocity(_leftGrenadePose, (newest.Position - oldest.Position) / elapsed);
        }

        private static Vector3 LeftReleasePoint(Pose pose) => pose.position + pose.rotation * LeftReleaseOffset;

        private static Vector3 LeftThrowVelocity(Pose pose, Vector3 recentVelocity)
        {
            Vector3 forward = pose.rotation * Vector3.forward;
            Vector3 velocity = recentVelocity * 1.05f + forward * 2.2f + Vector3.up * .8f;
            if (recentVelocity.sqrMagnitude < .12f) velocity += forward * 2f;
            return Vector3.ClampMagnitude(velocity, LeftThrowSpeedLimit);
        }

        private void UpdateLeftGrenadePreview(Pose pose)
        {
            if (!_leftGrenadeHeld) return;
            _leftGrenadePose = pose;
            if (_leftMotion.Count < 2) _leftGrenadeVelocity = LeftThrowVelocity(pose, Vector3.zero);
            else
            {
                var oldest = _leftMotion[0];
                var newest = _leftMotion[_leftMotion.Count - 1];
                Vector3 recent = (newest.Position - oldest.Position) / Mathf.Max(.001f, newest.Time - oldest.Time);
                _leftGrenadeVelocity = LeftThrowVelocity(pose, recent);
            }
            _leftGrenadeShot = ResolveLeftThrow(pose, _leftGrenadeVelocity);
            _effects?.LeftGrenadeAim(_leftThrowPath, _leftGrenadeShot.PathCount,
                _leftGrenadeShot.Point, _leftGrenadeShot.Normal, true, _leftGrenadeShot.Blocked);
        }

        private ShotSolution ResolveLeftThrow(Pose pose, Vector3 velocity)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers, false);
            _weaponVisuals?.ApplyLeftGrenadePose(pose, true);
            Physics.SyncTransforms();
            Vector3 origin = _weaponVisuals != null && _weaponVisuals.LeftGrenadeRelease != null
                ? _weaponVisuals.LeftGrenadeRelease.position : LeftReleasePoint(pose);
            Vector3 direction = velocity.sqrMagnitude > .001f ? velocity.normalized : pose.rotation * Vector3.forward;
            var result = new ShotSolution
            {
                Ray = new Ray(origin, direction), Point = origin, Normal = -direction,
                Blocked = true, ProjectileIndex = -1, PathCount = 1
            };
            _leftThrowPath[0] = origin;
            if (!IsFinite(origin)) return result;
            if (HeadCamera != null && (IsOriginBlocked(HeadCamera.position, null, null) ||
                GuardSegment(HeadCamera.position, pose.position, ref result))) return result;
            if (IsOriginBlocked(pose.position, null, null) || GuardSegment(pose.position, origin, ref result) ||
                IsOriginBlocked(origin, null, null)) return result;
            result = PredictTrajectory(origin, velocity, false, null, null, true, _leftThrowPath);
            result.Ray = new Ray(origin, direction);
            return result;
        }

        public void CancelPendingThrowForLifecycle() => CancelLeftGrenade();

        private void CancelLeftGrenade()
        {
            _leftGrenadeHeld = false;
            _leftMotion.Clear();
            _leftGrenadeVelocity = Vector3.zero;
            _leftGrenadeShot = default;
            _weaponVisuals?.ApplyLeftGrenadePose(default, false);
            _effects?.LeftGrenadeAim(_leftThrowPath, 0, Vector3.zero, Vector3.up, false, false);
        }

        private void FireOrCapture(InputDevice rightDev)
        {
            if (!TryGetRightAim(out Pose aim)) return;
            FireFromPose(aim);
        }

        // Native input validates tracking before this call. Editor QA can supply a real scene pose.
        // RefreshSafety still prevents this path from firing during a real unsafe XR session.
        private void FireFromPose(Pose aim)
        {
            if (Sim == null || !RefreshSafety()) return;
            if (SafetyPaused || Sim.Phase != GamePhase.Playing || RouteEncounter != null && RouteEncounter.Transitioning) return;
            InputDevice rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            bool photo = Sim.Equipment == EquipmentType.Camera;
            if (photo ? Sim.PhotoLeft > 0f : Sim.Cooldown > 0f || Sim.ReloadLeft > 0f) return;
            if (!photo && Sim.Ammo <= 0)
            {
                Sim.RequestReload();
                return;
            }
            ShotSolution shot = ResolveShot(aim);
            var proxy = !shot.Blocked && shot.HasHit ? shot.Hit.collider.GetComponent<EnemyHitProxy>() : null;
            string hitEnemyId = proxy != null ? proxy.EnemyId : null;
            bool headshot = proxy != null && proxy.IsHeadshot;

            if (photo)
            {
                if (Sim.TryTakePhoto(hitEnemyId, out bool captured))
                {
                    SendHaptics(rightDev, 0.2f, 0.05f);
                    if (captured && hitEnemyId != null && _enemyControllers.TryGetValue(hitEnemyId, out var ctrl))
                    {
                        ctrl.TriggerCapture();
                    }
                }
            }
            else
            {
                var weapon = Sim.CurrentWeapon;
                bool explosive = weapon.BlastRadius > 0f;
                int slot = explosive && !shot.Blocked ? FreeProjectileSlot() : -1;
                if (explosive && !shot.Blocked && slot < 0) return;
                // Explosives apply damage only on impact, never direct damage plus blast damage.
                if (Sim.TryShoot(explosive ? null : hitEnemyId, headshot, out bool didHit, out bool killed, out _))
                {
                    SendHaptics(rightDev, FireHapticAmplitude(Sim.Equipment), FireHapticDuration(Sim.Equipment));
                    AddFireRecoil(Sim.Equipment);
                    var hitKind = ResolveImpactKind(shot, hitEnemyId, headshot);
                    ShowShotEffectsWithKind(shot, hitKind);
                    if (shot.Blocked) return;
                    if (didHit)
                    {
                        _effects?.ConfirmHit(shot.Point, shot.Normal);
                        var hud = GetComponent<ShanghaiVRHud>();
                        if (headshot)
                        {
                            hud?.PlayHeadshot();
                            if (killed) hud?.NotifyHeadshotKill();
                        }
                        else hud?.PlayHit();
                    }
                    if (explosive)
                    {
                        bool rocket = Sim.Equipment == EquipmentType.Rocket;
                        SpawnProjectile(slot, shot.Ray.origin, LaunchVelocity(shot.Ray.direction, rocket),
                            rocket, false, weapon.BlastRadius, weapon.Damage, null, null);
                        return;
                    }
                    if (shot.ProjectileIndex >= 0)
                    {
                        InterceptProjectile(shot.ProjectileIndex);
                        return;
                    }
                    if (shot.HasHit)
                    {
                        var prop = shot.Hit.collider.GetComponentInParent<RouteProp>();
                        if (prop != null) RouteEncounter?.Hit(prop, weapon.Damage);
                        else DamageTarget(shot.Hit.collider.GetComponentInParent<CampaignTarget>(), weapon.Damage);
                    }
                    NotifyShotNearMiss(shot);
                    if (didHit && !killed && hitEnemyId != null && _enemyControllers.TryGetValue(hitEnemyId, out var ctrl))
                    {
                        ctrl.TriggerHit();
                    }
                }
            }
        }

        // Authentic weapon-tailored recoil impulses. Injected only after TryShoot actually
        // consumed a round, and applied exclusively to rendered transforms (never the aim ray).
        private void AddFireRecoil(EquipmentType equipment)
        {
            float kick, pitch, roll;
            switch (equipment)
            {
                case EquipmentType.Pistol:      // Mauser C96: crisp snappy kick with a slight roll
                    kick = .024f; pitch = -6.5f; roll = 1.6f; break;
                case EquipmentType.Gun:         // Thompson: punchy rapid controllable climb, alternating roll
                    kick = .018f; pitch = -4.2f;
                    roll = 3.1f * _recoilRollSign;
                    _recoilRollSign = -_recoilRollSign;
                    break;
                case EquipmentType.Rifle:       // Mauser bolt-action: heavy shoulder kick
                    kick = .042f; pitch = -10.5f; roll = 0f; break;
                case EquipmentType.MachineGun:  // ZB-26: rhythmic heavy chug
                    kick = .022f; pitch = -3.8f; roll = 0f; break;
                case EquipmentType.Rocket:      // Bazooka: deep backblast jolt
                    kick = .055f; pitch = -7.5f; roll = 0f; break;
                case EquipmentType.HeavyGun:    // Mounted Maxim: tight tripod vibration
                    kick = .012f; pitch = -1.8f; roll = 0f; break;
                default:                        // Camera capture and grenade throws have no firearm tail
                    return;
            }
            _recoilVelocity += kick * RecoilImpulseGain;
            _recoilPitch = Mathf.Max(_recoilPitch + pitch, -MaxRecoilPitch);
            if (roll != 0f) _recoilRoll = Mathf.Clamp(_recoilRoll + roll, -MaxRecoilRoll, MaxRecoilRoll);
        }

        private static float FireHapticAmplitude(EquipmentType equipment)
        {
            switch (equipment)
            {
                case EquipmentType.Rifle: return .75f;
                case EquipmentType.Rocket: return .85f;
                case EquipmentType.HeavyGun: return .55f;
                case EquipmentType.MachineGun: return .45f;
                case EquipmentType.Gun: return .4f;
                default: return .35f; // pistol snap and grenade thump
            }
        }

        private static float FireHapticDuration(EquipmentType equipment)
        {
            switch (equipment)
            {
                case EquipmentType.Rifle: return .07f;
                case EquipmentType.Rocket: return .09f;
                case EquipmentType.HeavyGun: return .05f;
                default: return .04f;
            }
        }

        // Reload finished: the fresh magazine seats with a crisp tactile bolt-rack kick
        // and a double-tap haptic tick on the controller.
        private void OnReloadCompleted()
        {
            _recoilVelocity += .02f * RecoilImpulseGain;
            _recoilPitch = Mathf.Max(_recoilPitch - 3.5f, -MaxRecoilPitch);
            SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.RightHand), .55f, .025f);
            _reloadHapticAt = Time.unscaledTime + .07f;
        }

        // Zero-GC per-frame integration of the recoil spring and reload tilt/dip.
        private void TickWeaponFeel(float delta)
        {
            if (delta <= 0f || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            float dt = Mathf.Min(delta, .05f);
            // Semi-implicit spring: the stock kicks back and settles without allocations.
            _recoilVelocity += (-RecoilKickStiffness * _recoilKick - RecoilKickDamping * _recoilVelocity) * dt;
            _recoilKick = Mathf.Max(0f, _recoilKick + _recoilVelocity * dt);
            if (_recoilKick == 0f && _recoilVelocity < 0f) _recoilVelocity = 0f;
            if (_recoilKick <= .00002f && _recoilVelocity <= .001f) { _recoilKick = 0f; _recoilVelocity = 0f; }
            _weaponVisuals?.SetBoltKick(Mathf.Clamp01(_recoilKick / .024f));
            float decay = Mathf.Exp(-RecoilAngleDecay * dt);
            _recoilPitch *= decay;
            _recoilRoll *= decay;
            if (Mathf.Abs(_recoilPitch) < .01f) _recoilPitch = 0f;
            if (Mathf.Abs(_recoilRoll) < .01f) _recoilRoll = 0f;
            bool reloading = Sim.ReloadLeft > 0f;
            _reloadTilt = Mathf.MoveTowards(_reloadTilt, reloading ? ReloadTiltTarget : 0f, dt * 210f);
            _reloadDip = Mathf.MoveTowards(_reloadDip, reloading ? ReloadDipTarget : 0f, dt * .34f);
            if (_reloadHapticAt >= 0f && Time.unscaledTime >= _reloadHapticAt)
            {
                _reloadHapticAt = -1f;
                SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.RightHand), .3f, .04f);
            }
        }

        // Cinematic Hasegawa duel-draw slow motion: while the boss holds his live draw window
        // (invulnerability spent and Warning rising) in the final tatami duel, time dips to
        // 0.55x for up to 1.1 unscaled seconds per draw cycle, easing in over the first frames.
        // SAFETY GUARD (absolute): Time.timeScale is written only while _xrObserved, or in a
        // non-batch session already at normal speed. The 10x/30x automated QA harness and any
        // externally owned time scale are never modified, and every exit path restores 1f.
        private void TickDuelSlowMo()
        {
            bool windowOpen = false;
            if (!SafetyPaused && Sim.Phase == GamePhase.Playing && Sim.StageIndex == 15 &&
                Sim.RouteIndex == 3 && _world != null && _world.DuelRoomActive)
            {
                var hasegawa = Sim.Enemies.Find(e => e.Encounter == EnemyEncounter.Hasegawa && e.Active);
                if (hasegawa != null && !hasegawa.Dead && hasegawa.PhaseLeft <= 0f && hasegawa.Warning > 0.05f)
                    windowOpen = true;
            }
            if (windowOpen && !_duelDrawWindowOpen)
            {
                // A fresh draw cycle earns a fresh slow-motion budget.
                _duelSlowMoBudget = DuelSlowMoMaxSeconds;
                _duelSlowMoElapsed = 0f;
            }
            _duelDrawWindowOpen = windowOpen;

            bool mayTouchTimeScale = _xrObserved || (!Application.isBatchMode && Time.timeScale <= 1.05f);
            if (!windowOpen || _duelSlowMoBudget <= 0f || !mayTouchTimeScale)
            {
                ClearDuelSlowMo();
                return;
            }
            _duelSlowMoBudget -= Time.unscaledDeltaTime;
            _duelSlowMoElapsed += Time.unscaledDeltaTime;
            _duelSlowMo = true;
            float ramp = Mathf.Clamp01(_duelSlowMoElapsed / DuelSlowMoRampSeconds);
            Time.timeScale = Mathf.Lerp(1f, DuelSlowMoScale, ramp * ramp);
        }

        private void ClearDuelSlowMo()
        {
            if (!_duelSlowMo) return; // never rewrite a time scale this controller does not own
            _duelSlowMo = false;
            _duelSlowMoElapsed = 0f;
            // Reclaim only the scale we are still holding; an externally changed value is left alone.
            if (Time.timeScale <= 1.05f) Time.timeScale = 1f;
        }

        // Sole preview/fire entry: callers can supply a real Pose for Physics QA without a fake XR device.
        private ShotSolution ResolveShot(Pose aim)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers, false);
            if (!IsValidRotation(aim.rotation) || !IsFinite(aim.position))
                return PublishAim(new ShotSolution
                {
                    Ray = new Ray(Vector3.zero, Vector3.forward), Point = Vector3.zero,
                    Normal = Vector3.back, Blocked = true, ProjectileIndex = -1
                });
            aim.rotation = aim.rotation.normalized;
            SyncEquipmentVisuals();
            // Never let the visual recoil/reload offsets corrupt the raycast aim origin/direction.
            ApplyAimPose(aim, includeVisualKick: false);
            Physics.SyncTransforms();
            Vector3 origin = ActiveMuzzlePoint != null ? ActiveMuzzlePoint.position : aim.position;
            Vector3 direction = aim.rotation * Vector3.forward;
            var ray = new Ray(origin, direction);
            var result = new ShotSolution
            {
                Ray = ray, Point = origin, Normal = -direction, ProjectileIndex = -1, Blocked = true
            };
            _shotPath[0] = origin;
            if (!IsFinite(origin)) return PublishAim(result);

            // Guard head->hand as well as hand->barrel: both hand and muzzle may be beyond a thin wall.
            if (HeadCamera != null)
            {
                if (IsOriginBlocked(HeadCamera.position, null, null))
                {
                    result.Point = HeadCamera.position;
                    return PublishAim(result);
                }
                if (GuardSegment(HeadCamera.position, aim.position, ref result)) return PublishAim(result);
            }
            if (IsOriginBlocked(aim.position, null, null))
            {
                result.Point = aim.position;
                return PublishAim(result);
            }
            Vector3 breech = Sim.Equipment == EquipmentType.HeavyGun && ActiveWeaponTransform != null
                ? ActiveWeaponTransform.position : aim.position;
            if (GuardSegment(aim.position, breech, ref result) ||
                GuardSegment(breech, origin, ref result) || IsOriginBlocked(origin, null, null)) return PublishAim(result);

            if (Sim.Equipment == EquipmentType.Grenade)
            {
                result = PredictTrajectory(origin, LaunchVelocity(direction, false), false, null, null, true, _shotPath);
                result.Ray = ray;
                return PublishAim(result);
            }
            result = TraceSegment(ray, ShotRange, null, null, Sim.Equipment != EquipmentType.Camera);
            result.PathCount = 2;
            _shotPath[1] = result.Point;
            return PublishAim(result);
        }

        private ShotSolution PublishAim(ShotSolution shot)
        {
            shot.ObserverBlocked = ObserverBlocksAim(shot);
            AimPoint = shot.Point;
            AimBlocked = shot.Blocked;
            AimObserverBlocked = shot.ObserverBlocked;
            return shot;
        }

        private bool ObserverBlocksAim(ShotSolution shot)
        {
            if (HeadCamera == null) return false;
            Vector3 delta = shot.Point - HeadCamera.position;
            if (delta.sqrMagnitude < .000001f) return false;
            float distance = delta.magnitude;
            bool hit = TryNearestHit(new Ray(HeadCamera.position, delta / distance), distance + .02f,
                null, null, out RaycastHit contact, out bool overflow);
            if (overflow) return true;
            if (!hit || contact.distance >= distance + .001f) return false;
            if (shot.HasHit && contact.collider == shot.Hit.collider &&
                Vector3.Dot(contact.normal, shot.Hit.normal) > .98f &&
                Mathf.Abs(Vector3.Dot(contact.point - shot.Point, shot.Hit.normal)) < .025f)
                return false; // Same plane, not a different face of the same BoxCollider.
            return true;
        }

        private bool GuardSegment(Vector3 from, Vector3 to, ref ShotSolution result)
        {
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < 0.000001f) return false;
            bool hit = TryNearestHit(new Ray(from, delta.normalized), delta.magnitude, null, null,
                out RaycastHit contact, out bool overflow);
            if (!hit && !overflow) return false;
            result.Point = hit ? contact.point : from;
            result.Normal = hit ? contact.normal : -delta.normalized;
            result.Hit = contact;
            result.HasHit = hit;
            return true;
        }

        private ShotSolution TraceSegment(Ray ray, float distance, Transform shooter, string shooterId, bool intercept)
        {
            bool hasHit = TryNearestHit(ray, distance, shooter, shooterId, out RaycastHit hit, out bool overflow);
            var result = new ShotSolution
            {
                Ray = ray, HasHit = hasHit, Hit = hit, Blocked = overflow, ProjectileIndex = -1,
                Point = overflow ? ray.origin : hasHit ? hit.point : ray.GetPoint(distance),
                Normal = hasHit ? hit.normal : -ray.direction
            };
            if (overflow || !intercept) return result;
            float nearest = hasHit ? hit.distance : distance;
            for (int i = 0; i < _projectiles.Length; i++)
            {
                var p = _projectiles[i];
                if (!p.Active || !p.Hostile) continue;
                Vector3 offset = ray.origin - p.Position;
                const float radius = 0.13f;
                float b = Vector3.Dot(offset, ray.direction);
                float discriminant = b * b - (offset.sqrMagnitude - radius * radius);
                if (discriminant < 0f) continue;
                float t = -b - Mathf.Sqrt(discriminant);
                if (t < 0f) t = offset.sqrMagnitude <= radius * radius ? 0f : float.PositiveInfinity;
                if (t >= nearest) continue;
                nearest = t;
                result.ProjectileIndex = i;
                result.HasHit = false;
                result.Point = ray.GetPoint(t);
                result.Normal = (result.Point - p.Position).normalized;
            }
            return result;
        }

        private void UpdateAimPreview(Pose aim)
        {
            bool visible = Sim != null && !SafetyPaused && Sim.Phase == GamePhase.Playing &&
                (RouteEncounter == null || !RouteEncounter.Transitioning);
            if (!visible)
            {
                _effects?.Aim(Vector3.zero, Vector3.back, Vector3.zero, false, false, _shotPath, 0);
                return;
            }
            var shot = ResolveShot(aim);
            _effects?.Aim(shot.Point, shot.Normal, HeadCamera != null ? HeadCamera.position : aim.position,
                shot.Blocked, ReticleVisible && !shot.ObserverBlocked, _shotPath, shot.Blocked ? 0 : shot.PathCount, ReticleScale,
                ReticleVisible && HitMarkerVisible());
        }

        private bool HitMarkerVisible()
        {
            if (_effects == null || HeadCamera == null || !_effects.TryGetHitPoint(out Vector3 point)) return false;
            Vector3 delta = point - HeadCamera.position;
            if (delta.sqrMagnitude < .000001f) return true;
            if (IsOriginBlocked(HeadCamera.position, null, null)) return false;
            bool hit = TryNearestHit(new Ray(HeadCamera.position, delta.normalized), delta.magnitude,
                null, null, out RaycastHit contact, out bool overflow);
            // A hit at the marker's own contact is allowed; unrelated earlier surfaces are not.
            bool ownEnemyVolume = hit && contact.collider.GetComponent<EnemyHitProxy>() != null &&
                (contact.collider.ClosestPoint(point) - point).sqrMagnitude < .000001f;
            return !overflow && (!hit || ownEnemyVolume || Vector3.Distance(contact.point, point) <= .001f);
        }

        private ImpactKind ResolveImpactKind(ShotSolution shot, string hitEnemyId, bool headshot)
        {
            if (!string.IsNullOrEmpty(hitEnemyId))
            {
                if (_enemyControllers.TryGetValue(hitEnemyId, out var ec) && ec.State != null && ec.State.IsVehicle)
                    return ImpactKind.Metal;
                return headshot ? ImpactKind.Headshot : ImpactKind.Flesh;
            }
            if (shot.HasHit && shot.Hit.collider != null)
            {
                string n = shot.Hit.collider.gameObject.name;
                if (n.IndexOf("Metal", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Iron", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Car", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Tank", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Gate", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Steel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return ImpactKind.Metal;
                if (n.IndexOf("Wood", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Crate", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Pew", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Shutter", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Barricade", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return ImpactKind.Wood;
            }
            return ImpactKind.Masonry;
        }

        // Presentation-only QA entry. It neither samples/forges tracking nor changes simulation state.
        private void ShowShotEffects(ShotSolution shot) => ShowShotEffectsWithKind(shot, ImpactKind.Masonry);

        private void ShowShotEffectsWithKind(ShotSolution shot, ImpactKind kind)
        {
            if (_effects == null) return;
            if (shot.Blocked)
            {
                if (shot.HasHit) _effects.Impact(shot.Point, shot.Normal, false, kind);
                return;
            }
            bool explosive = Sim.CurrentWeapon.BlastRadius > 0f;
            if (Sim.Equipment != EquipmentType.Grenade)
                _effects.Flash(shot.Ray.origin, shot.Ray.direction,
                    Sim.Equipment == EquipmentType.Rocket || Sim.Equipment == EquipmentType.HeavyGun);
            if (explosive) return;
            if (Sim.Equipment != EquipmentType.Camera && ActiveWeaponTransform != null)
            {
                Transform basis = RightController != null ? RightController : ActiveWeaponTransform;
                bool rifleCase = Sim.Equipment == EquipmentType.Rifle ||
                    Sim.Equipment == EquipmentType.MachineGun || Sim.Equipment == EquipmentType.HeavyGun;
                _effects.EjectShell(ActiveWeaponTransform.position + basis.forward * 0.05f, basis.right, basis.up, basis.forward, rifleCase);
                // Realistic delayed brass bounce: the spent casing lands ~0.45m right and 1.15m
                // below the weapon about a quarter second after ejection.
                _spatialAudio?.PlayDelayedAt("sfx_shell",
                    ActiveWeaponTransform.position + basis.right * 0.45f - Vector3.up * 1.15f, 0.26f, 0.48f);
            }
            _effects.Tracer(shot.Ray.origin, shot.Point);
            if (shot.HasHit || shot.ProjectileIndex >= 0) _effects.Impact(shot.Point, shot.Normal, false, kind);
        }

        private void NotifyShotNearMiss(ShotSolution shot)
        {
            Vector3 delta = shot.Point - shot.Ray.origin;
            foreach (var enemy in Sim.Enemies)
            {
                if (!enemy.IsPresent) continue;
                Vector3 center = enemy.Pos + Vector3.up * 1.2f;
                float t = delta.sqrMagnitude < 0.001f ? 0f :
                    Mathf.Clamp01(Vector3.Dot(center - shot.Ray.origin, delta) / delta.sqrMagnitude);
                Vector3 closest = shot.Ray.origin + delta * t;
                if ((closest - center).sqrMagnitude <= 1.44f && EnemyVisibleFrom(closest, enemy))
                    Sim.NotifyNearMiss(center, 0.35f);
            }
        }

        private void DamageTarget(CampaignTarget target, int damage)
        {
            if (target == null || target.StageIndex != Sim.StageIndex) return;
            if (target.Civilian) Sim.DamageCivilian(damage);
            else Sim.DamageObjective(damage);
        }

        private void UpdateEnemyLineOfSight()
        {
            if (HeadCamera == null || _enemyControllers.Count == 0) return;
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            foreach (var ctrl in _enemyControllers.Values)
            {
                if (ctrl.State == null || !ctrl.State.IsPresent || ctrl.MuzzlePoint == null) continue;
                Sim.SetEnemyLineOfSight(ctrl.State.Id,
                    EnemyBoreClear(ctrl) && ClearLine(ctrl.MuzzlePoint.position, HeadCamera.position, ctrl.transform, ctrl.State.Id));
            }
        }

        private bool EnemyBoreClear(EnemyController ctrl)
        {
            var enemy = ctrl.State;
            Vector3 breech = enemy.Pos + Vector3.up * (enemy.IsVehicle ? 1.5f : enemy.Crouched ? 0.65f : 1.15f);
            return ClearLine(breech, ctrl.MuzzlePoint.position, ctrl.transform, enemy.Id);
        }

        private bool ClearLine(Vector3 from, Vector3 to, Transform shooter = null, string shooterId = null)
        {
            Vector3 delta = to - from;
            if (IsOriginBlocked(from, shooter, shooterId)) return false;
            if (delta.sqrMagnitude < 0.000001f) return true;
            return !TryNearestHit(new Ray(from, delta.normalized), delta.magnitude, shooter, shooterId,
                out _, out bool overflow) && !overflow;
        }

        private void HandleEnemyFire(SimEvent ev)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            if (SafetyPaused || Sim.Phase != GamePhase.Playing ||
                !_enemyControllers.TryGetValue(ev.EnemyId, out var ctrl) || HeadCamera == null ||
                ctrl.State == null || !ctrl.State.IsPresent || ctrl.MuzzlePoint == null) return;
            ctrl.TriggerFire();
            Vector3 from = ctrl.MuzzlePoint.position;
            Vector3 to = HeadCamera.position;
            Vector3 dir = to - from;
            float dist = dir.magnitude;
            if (dist <= 0.001f || !EnemyBoreClear(ctrl) || IsOriginBlocked(from, ctrl.transform, ev.EnemyId)) return;
            // NonAlloc results are unordered. Exclude the shooter before choosing the nearest blocker.
            bool blocked = TryNearestHit(new Ray(from, dir / dist), dist, ctrl.transform, ev.EnemyId,
                out var hit, out bool overflow);
            _effects?.Flash(from, dir / dist);
            // 3D spatial enemy gunshot from the live muzzle: vehicles thud, snipers crack, rifles pop.
            _spatialAudio?.PlayAt(ctrl.State.IsVehicle ? "sfx_heavy" :
                ctrl.State.Role == EnemyRole.Sniper ? "sfx_rifle" : "sfx_pistol", from, 0.80f);
            if (!overflow) _effects?.Tracer(from, blocked ? hit.point : to, true);
            if (blocked) _effects?.Impact(hit.point, hit.normal);
            if (blocked || overflow) return;

            if (HurtPlayer(ev.Damage)) GetComponent<ShanghaiVRHud>()?.NotifyIncomingHit(from);
        }

        // Returns true only when the damage actually landed; callers use it to show the
        // directional hit indicator for shots/blasts that truly reached the player.
        private bool HurtPlayer(int damage)
        {
            if (!Sim.ApplyPlayerDamage(damage)) return false;
            SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), 0.5f, 0.08f);
            SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.RightHand), 0.5f, 0.08f);
            return true;
        }

        private void HandleEnemyMelee(SimEvent ev)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            if (SafetyPaused || Sim.Phase != GamePhase.Playing || HeadCamera == null ||
                !_enemyControllers.TryGetValue(ev.EnemyId, out var ctrl) || !ctrl.State.IsPresent) return;
            Vector3 from = ctrl.State.Pos + Vector3.up * 1.1f;
            Vector3 chest = HeadCamera.position - Vector3.up * 0.3f;
            // AI stops at 2.7m for a sword lunge; check against the real tracked body, not rig Z.
            float reach = ctrl.State.Role == EnemyRole.Suicide ? 3.6f : 2.8f;
            if ((from - chest).sqrMagnitude > reach * reach ||
                !ClearLine(from, chest, ctrl.transform, ev.EnemyId)) return;
            ctrl.TriggerFire();
            if (ctrl.State.Role == EnemyRole.Suicide)
            {
                _effects?.Impact(from, Vector3.up, true);
                _spatialAudio?.PlayAt("sfx_explosion", from, 0.95f);
                GetComponent<ShanghaiVRHud>()?.PlayExplosion();
            }
            else _effects?.Slash(from, (chest - from).normalized);
            if (HurtPlayer(ev.Damage)) GetComponent<ShanghaiVRHud>()?.NotifyIncomingHit(from);
        }

        private static Vector3 LaunchVelocity(Vector3 direction, bool rocket)
        {
            return rocket ? direction * 36f : direction * 14f + Vector3.up * 3f;
        }

        private int FreeProjectileSlot()
        {
            for (int i = 0; i < _projectiles.Length; i++)
                if (!_projectiles[i].Active) return i;
            return -1; // Never evict a live hazard or grow the pool.
        }

        private ShotSolution PredictTrajectory(Vector3 origin, Vector3 velocity, bool rocket, Transform shooter,
            string shooterId, bool intercept, Vector3[] path)
        {
            Vector3 gravity = rocket ? Vector3.zero : Vector3.down * 9.81f;
            var result = new ShotSolution { Point = origin, Normal = Vector3.up, ProjectileIndex = -1 };
            float travelled = 0f;
            path[0] = origin;
            for (int step = 1; step < path.Length; step++)
            {
                Vector3 next = origin + velocity * ProjectileStep + gravity * (0.5f * ProjectileStep * ProjectileStep);
                Vector3 delta = next - origin;
                if (rocket) delta = Vector3.ClampMagnitude(delta, ShotRange - travelled);
                result = TraceSegment(new Ray(origin, delta.normalized), delta.magnitude, shooter, shooterId, intercept);
                path[step] = result.Point;
                result.PathCount = step + 1;
                if (result.HasHit || result.Blocked || result.ProjectileIndex >= 0) return result;
                travelled += delta.magnitude;
                if (rocket && travelled >= ShotRange - 0.001f) return result;
                velocity += gravity * ProjectileStep;
                origin = next;
            }
            return result;
        }

        private void LaunchEnemyProjectile(SimEvent ev)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            if (SafetyPaused || Sim.Phase != GamePhase.Playing || HeadCamera == null ||
                !_enemyControllers.TryGetValue(ev.EnemyId, out var ctrl) || ctrl.State == null ||
                (!ctrl.State.IsPresent && !(ctrl.State.Role == EnemyRole.Suicide && ctrl.State.Active && ctrl.State.Dead)) ||
                ctrl.MuzzlePoint == null) return;
            int slot = FreeProjectileSlot();
            if (slot < 0) return;
            Vector3 from = ctrl.MuzzlePoint.position;
            if (!EnemyBoreClear(ctrl) || IsOriginBlocked(from, ctrl.transform, ev.EnemyId)) return;
            Vector3 target = HeadCamera.position - Vector3.up * 0.25f;
            Vector3 delta = target - from;
            bool rocket = ev.Kind == "enemy-rocket";
            bool shuriken = ctrl.State.Role == EnemyRole.Ninja;
            float flightTime = Mathf.Clamp(delta.magnitude / 11f, 0.7f, 2.5f);
            Vector3 velocity = rocket || shuriken ? delta.normalized * (shuriken ? 14f : 20f) :
                delta / flightTime + Vector3.up * (4.905f * flightTime);
            ctrl.TriggerFire();
            SpawnProjectile(slot, from, velocity, rocket || shuriken, true, shuriken ? 0.32f : rocket ? 3.5f : 3f,
                ev.Damage, ctrl.transform, ev.EnemyId, shuriken);
        }

        private void SpawnProjectile(int slot, Vector3 from, Vector3 velocity, bool rocket, bool hostile,
            float radius, int damage, Transform shooter, string shooterId, bool shuriken = false)
        {
            _projectiles[slot] = new Projectile
            {
                Active = true, Hostile = hostile, Rocket = rocket, Position = from, Velocity = velocity,
                Radius = radius, Damage = damage, Shooter = shooter, ShooterId = shooterId, Shuriken = shuriken
            };
            _effects?.Projectile(slot, from, velocity, rocket, hostile, shuriken);
            if (!hostile) return;
            var landing = PredictTrajectory(from, velocity, rocket, shooter, shooterId, false, _warningPath);
            // Do not advertise a blast ring on the far side of the first actual obstacle.
            _effects?.Warning(slot, _warningPath, landing.PathCount, landing.Point,
                landing.HasHit ? landing.Normal : Vector3.up, radius);
        }

        private void TickProjectiles(float dt)
        {
            if (Sim == null || SafetyPaused || Sim.Phase != GamePhase.Playing ||
                dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            bool active = false;
            for (int i = 0; i < _projectiles.Length; i++) active |= _projectiles[i].Active;
            if (!active) return;
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            dt = Mathf.Min(dt, 0.05f);
            for (int i = 0; i < _projectiles.Length; i++)
            {
                if (!_projectiles[i].Active) continue;
                var p = _projectiles[i];
                p.Accumulator += dt;
                while (p.Active && p.Accumulator >= ProjectileStep)
                {
                    // A moving blocker can envelop a projectile between sweeps. Never raycast out of its interior.
                    if (IsOriginBlocked(p.Position, p.Shooter, p.ShooterId))
                    {
                        p.Active = false;
                        _effects?.HideProjectile(i);
                        break;
                    }
                    p.Accumulator -= ProjectileStep;
                    p.Age += ProjectileStep;
                    Vector3 gravity = p.Rocket ? Vector3.zero : Vector3.down * 9.81f;
                    Vector3 next = p.Position + p.Velocity * ProjectileStep + gravity * (0.5f * ProjectileStep * ProjectileStep);
                    Vector3 delta = next - p.Position;
                    if (p.Rocket) delta = Vector3.ClampMagnitude(delta, ShotRange - p.Travelled);
                    next = p.Position + delta;
                    p.Travelled += delta.magnitude;
                    var hit = TraceSegment(new Ray(p.Position, delta.normalized), delta.magnitude, p.Shooter,
                        p.ShooterId, !p.Hostile);
                    // Player colliders are ignored by scene rays, so sweep the tracked body separately.
                    bool playerHit = p.Hostile && PlayerSegmentHit(p.Position, hit.Point);
                    if (hit.HasHit || hit.Blocked || hit.ProjectileIndex >= 0 || playerHit ||
                        p.Age >= 3.2f - 0.0001f || p.Rocket && p.Travelled >= ShotRange - 0.001f)
                    {
                        p.Active = false;
                        _projectiles[i] = p;
                        _effects?.HideProjectile(i);
                        if (!hit.Blocked)
                        {
                            if (hit.ProjectileIndex >= 0) InterceptProjectile(hit.ProjectileIndex);
                            if (p.Shuriken)
                            {
                                _effects?.Impact(hit.Point, hit.Normal);
                                if (playerHit && HeadCamera != null &&
                                    ClearLine(p.Position, HeadCamera.position - Vector3.up * 0.28f, p.Shooter, p.ShooterId))
                                    HurtPlayer(p.Damage);
                            }
                            else Explode(hit.Point + (hit.HasHit ? hit.Normal * 0.025f : Vector3.zero), p.Radius, p.Damage, p.Hostile);
                        }
                        break;
                    }
                    p.Position = next;
                    p.Velocity += gravity * ProjectileStep;
                }
                _projectiles[i] = p;
                if (p.Active) _effects?.Projectile(i, p.Position, p.Velocity, p.Rocket, p.Hostile, p.Shuriken);
                if (Sim.Phase != GamePhase.Playing) break;
            }
        }

        private bool PlayerSegmentHit(Vector3 from, Vector3 to)
        {
            if (HeadCamera == null) return false;
            Vector3 delta = to - from;
            Vector3 chest = HeadCamera.position - Vector3.up * 0.28f;
            float t = delta.sqrMagnitude < 0.000001f ? 0f : Mathf.Clamp01(Vector3.Dot(chest - from, delta) / delta.sqrMagnitude);
            return (from + delta * t - chest).sqrMagnitude <= 0.32f * 0.32f;
        }

        private void InterceptProjectile(int index)
        {
            if (index < 0 || index >= _projectiles.Length || !_projectiles[index].Active) return;
            var p = _projectiles[index];
            _projectiles[index].Active = false;
            _effects?.HideProjectile(index);
            // Interception neutralizes hostile damage; the visible air burst cannot hit through cover.
            _effects?.Impact(p.Position, Vector3.up, !p.Shuriken);
            if (!p.Shuriken) GetComponent<ShanghaiVRHud>()?.PlayExplosion();
        }

        private bool EnemyVisibleFrom(Vector3 from, EnemyState enemy)
        {
            _enemyControllers.TryGetValue(enemy.Id, out var ctrl);
            if (IsOriginBlocked(from, ctrl != null ? ctrl.transform : null, enemy.Id)) return false;
            Vector3 to = enemy.Pos + Vector3.up * (enemy.Crouched ? 0.65f : 1.15f);
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return true;
            bool hit = TryNearestHit(new Ray(from, delta.normalized), delta.magnitude, null, null,
                out var contact, out bool overflow);
            if (overflow) return false;
            if (!hit) return true;
            var proxy = contact.collider.GetComponent<EnemyHitProxy>();
            return proxy != null && proxy.EnemyId == enemy.Id;
        }

        private void Explode(Vector3 center, float radius, int damage, bool hostile)
        {
            using var poses = new EnemyPhysicsScope(_enemyControllers);
            if (Sim == null || SafetyPaused || Sim.Phase != GamePhase.Playing ||
                RouteEncounter != null && RouteEncounter.Transitioning) return;
            _effects?.Impact(center, Vector3.up, true);
            GetComponent<ShanghaiVRHud>()?.PlayExplosion();
            // Full-weight 3D explosion at the blast seat so cover muffles and distance attenuates.
            _spatialAudio?.PlayAt("sfx_explosion", center, 1.0f, 0.08f);
            if (hostile)
            {
                if (HeadCamera == null) return;
                Vector3 chest = HeadCamera.position - Vector3.up * 0.25f;
                float distance = Vector3.Distance(center, chest);
                if (distance <= radius && ClearLine(center, chest) &&
                    HurtPlayer(Mathf.Max(1, Mathf.RoundToInt(damage * Mathf.Lerp(1f, 0.3f, distance / radius)))))
                    GetComponent<ShanghaiVRHud>()?.NotifyIncomingHit(center);
                return;
            }
            _blastVisible.Clear();
            foreach (var enemy in Sim.Enemies)
            {
                if (!enemy.IsPresent || Vector3.Distance(center, enemy.Pos + Vector3.up) > radius) continue;
                if (EnemyVisibleFrom(center, enemy)) _blastVisible.Add(enemy.Id);
            }
            bool damagedEnemy = Sim.ApplyExplosion(center, radius, damage, _blastVisible.ToArray());
            if (damagedEnemy) _effects?.ConfirmHit(center, Vector3.up);
            DamageRouteProps(center, radius, damage);
            foreach (var target in _targets)
            {
                if (target == null || !target.gameObject.activeInHierarchy || target.StageIndex != Sim.StageIndex) continue;
                var col = target.GetComponentInChildren<Collider>();
                Vector3 point = col != null ? col.bounds.center : target.transform.position;
                Vector3 delta = point - center;
                if (delta.magnitude > radius || delta.sqrMagnitude < 0.000001f ||
                    IsOriginBlocked(center, target.transform, null)) continue;
                bool hit = TryNearestHit(new Ray(center, delta.normalized), delta.magnitude, null, null,
                    out var contact, out bool overflow);
                if (!overflow && (!hit || contact.collider.GetComponentInParent<CampaignTarget>() == target))
                    DamageTarget(target, damage);
            }
        }

        internal void ExplodeRouteProp(Vector3 center, float radius, int damage)
        {
            if (RouteEncounter == null || !RouteEncounter.CanInteract) return;
            Explode(center, radius, damage, false);
        }

        private void DamageRouteProps(Vector3 center, float radius, int damage)
        {
            if (RouteEncounter == null || !RouteEncounter.CanInteract) return;
            var props = RouteEncounter.Props;
            ulong visible = 0;
            // Snapshot LOS before consuming any blocker; a chain explosion does not tunnel through a wall.
            for (int i = 0; i < props.Count && i < 64; i++)
            {
                var prop = props[i];
                if (prop.Consumed || !prop.gameObject.activeInHierarchy || !prop.HitCollider.enabled) continue;
                Vector3 point = prop.HitCollider.ClosestPoint(center);
                Vector3 delta = point - center;
                if (delta.sqrMagnitude > radius * radius || IsOriginBlocked(center, prop.transform, null)) continue;
                bool hit = TryNearestHit(new Ray(center, delta.normalized), delta.magnitude + .015f, null, null,
                    out var contact, out bool overflow);
                if (!overflow && (!hit || contact.collider.GetComponentInParent<RouteProp>() == prop))
                    visible |= 1UL << i;
            }
            for (int i = 0; i < props.Count && i < 64; i++)
                if ((visible & (1UL << i)) != 0) RouteEncounter.Hit(props[i], damage);
        }

        private void ClearCombat(bool projectiles)
        {
            _lastAimPreviewFrame = -1;
            CancelLeftGrenade();
            _effects?.Clear(projectiles);
            RouteEncounter?.AbortBlink();
            if (projectiles)
                for (int i = 0; i < _projectiles.Length; i++) _projectiles[i] = default;
        }

        private bool IgnoreCollider(Collider collider, Transform shooter, string shooterId)
        {
            Transform t = collider.transform;
            if (t.IsChildOf(XROrigin != null ? XROrigin : transform)) return true;
            if (shooter != null && t.IsChildOf(shooter)) return true;
            return shooterId != null && collider.TryGetComponent<EnemyHitProxy>(out var proxy) &&
                proxy.EnemyId == shooterId;
        }

        private bool IsOriginBlocked(Vector3 origin, Transform shooter, string shooterId)
        {
            int count = Physics.OverlapSphereNonAlloc(origin, 0.01f, _overlaps, ObstacleMask,
                QueryTriggerInteraction.Ignore);
            if (count == _overlaps.Length) return true;
            for (int i = 0; i < count; i++)
                if (_overlaps[i] != null && !IgnoreCollider(_overlaps[i], shooter, shooterId)) return true;
            return false;
        }

        private bool TryNearestHit(Ray ray, float distance, Transform shooter, string shooterId,
            out RaycastHit nearest, out bool overflow)
        {
            nearest = default;
            int count = Physics.RaycastNonAlloc(ray, _rayHits, distance, ObstacleMask, QueryTriggerInteraction.Ignore);
            overflow = count == _rayHits.Length;
            if (overflow) return false; // Fail closed instead of trusting a truncated, unordered result.
            bool found = false;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _rayHits[i];
                if (hit.collider == null || IgnoreCollider(hit.collider, shooter, shooterId) ||
                    hit.distance >= nearestDistance) continue;
                nearest = hit;
                nearestDistance = hit.distance;
                found = true;
            }
            return found;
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

        private static void SendHaptics(InputDevice dev, float amp, float dur)
        {
            if (IsTracked(dev) && dev.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
            {
                dev.SendHapticImpulse(0, amp, dur);
            }
        }
    }
}
