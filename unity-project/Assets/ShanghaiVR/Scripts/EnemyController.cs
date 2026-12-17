using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    /// <summary>
    /// Attached to bone-driven invisible colliders (HeadHitAnchor / TorsoHitAnchor / Hips)
    /// for headshot/body detection in the authoritative animated physics pose.
    /// Cosmetic interpolation and impact offsets must never displace these proxies.
    /// </summary>
    public class EnemyHitProxy : MonoBehaviour
    {
        public string EnemyId;
        public bool IsHeadshot;
    }

    public class EnemyController : MonoBehaviour
    {
        public EnemyState State { get; private set; }
        public Transform MuzzlePoint { get; private set; }
        public bool HasLegacyAnimation => _legacyAnim != null;
        public bool HasRequiredAnimationClips { get; private set; }
        public bool HasBoneHitProxies { get; private set; }
        public bool HasMuzzleAnchor { get; private set; }
        public bool HitProxiesEnabled { get; private set; }
        public bool OneShotActive => _oneShotClip.Length > 0;
        public bool TerminalVisualActive => _terminal != TerminalVisual.None && gameObject.activeSelf;
        public bool AnimationFrozen
        {
            get
            {
                if (!_paused || _legacyAnim == null || _legacyAnim.enabled) return false;
                foreach (var name in _animationStateNames)
                {
                    var state = _legacyAnim[name];
                    if (state != null && state.speed != 0f) return false;
                }
                return true;
            }
        }

        private enum TerminalVisual { None, Death, Capture }
        private struct AnimationSnapshot
        {
            public float Speed;
            public float Time;
            public float Weight;
            public bool Enabled;
        }
        private static readonly string[] RequiredClips = { "idle", "walk", "aim", "fire", "hit", "death", "capture" };
        private readonly List<Collider> _hitColliders = new List<Collider>(3);
        private Collider[] _allColliders = new Collider[0];
        private Animation _legacyAnim;
        private string[] _animationStateNames = new string[0];
        private AnimationSnapshot[] _pausedStates = new AnimationSnapshot[0];
        private Vector3 _defaultScale;
        private Quaternion _defaultRotation;
        private Quaternion _terminalRotation;
        private Vector3 _prevPos;
        private bool _hasPrevPos;
        private bool _initialized;
        private bool _paused;
        private bool _shuttingDown;
        private string _baseClip = "";
        private string _oneShotClip = "";
        private float _oneShotAge;
        private float _oneShotDuration;
        private TerminalVisual _terminal;
        private float _terminalAge;
        private float _terminalDuration;
        private bool _terminalClipStarted;
        private bool _terminalHasClip;
        private ShanghaiEnemyVisuals _visuals;
        private bool _recovering;
        private int _physicsPoseDepth;
        private bool _restorePhysicsPose;
        private readonly Vector3[] _proxyLocalPositions = new Vector3[3];
        private readonly Vector3[] _proxyWorldPositions = new Vector3[3];
        private readonly Quaternion[] _proxyWorldRotations = new Quaternion[3];
        private bool _hasPhysicsPose;
        private float _visualCrouch, _visualPeekOffset;
        private float _hitFlinchLeft, _hitFlinchSide, _fireRecoilLeft;
        private float _deathSide, _deathCrouch;
        private const float CoverBlendDuration = .16f;
        private const float HitFlinchDuration = .34f;
        private const float FireRecoilDuration = .18f;
        private Vector3 CastScale => _visuals != null ? Vector3.Scale(_defaultScale, _visuals.BodyScale) : _defaultScale;

        public void Initialize(EnemyState state)
        {
            SetPaused(false);
            State = state;
            if (!_initialized)
            {
                _defaultScale = transform.localScale;
                _defaultRotation = transform.rotation;
            }

            _legacyAnim = GetComponentInChildren<Animation>(true);
            if (!_initialized) _visuals = new ShanghaiEnemyVisuals(transform, state);
            if (_visuals.Vehicle && _legacyAnim != null)
            {
                _legacyAnim.Stop();
                _legacyAnim.enabled = false;
                _legacyAnim = null;
            }
            HasRequiredAnimationClips = _legacyAnim != null;
            var animationStateNames = new List<string>();
            if (_legacyAnim != null)
            {
                _legacyAnim.playAutomatically = false;
                _legacyAnim.enabled = true;
                _legacyAnim.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (AnimationState animationState in _legacyAnim)
                {
                    animationState.speed = 1f;
                    animationState.layer = animationState.name == "fire" || animationState.name == "hit" ? 1 : 0;
                    animationState.wrapMode = animationState.name == "fire" || animationState.name == "hit"
                        ? WrapMode.Once
                        : animationState.name == "death" || animationState.name == "capture" ? WrapMode.ClampForever : WrapMode.Loop;
                    animationStateNames.Add(animationState.name);
                }
                foreach (var clipName in RequiredClips)
                {
                    var clip = _legacyAnim.GetClip(clipName);
                    HasRequiredAnimationClips &= clip != null && clip.legacy;
                }
            }
            _animationStateNames = animationStateNames.ToArray();
            _pausedStates = new AnimationSnapshot[_animationStateNames.Length];
            MuzzlePoint = _visuals.Muzzle ?? FindDeepChild(transform, "MuzzlePoint") ?? transform;
            HasMuzzleAnchor = MuzzlePoint != transform;

            if (!_initialized && _visuals.Vehicle)
            {
                _hitColliders.Add(AttachBoxProxy("VehicleHullHitProxy", transform, new Vector3(2.1f, .85f, 3.7f), new Vector3(0f, .85f, 0f)));
                _hitColliders.Add(AttachBoxProxy("VehicleTurretHitProxy", transform, new Vector3(1.55f, .7f, 1.5f), new Vector3(0f, 1.5f, .08f)));
                _hitColliders.Add(AttachBoxProxy("VehicleRunningGearHitProxy", transform, new Vector3(2.7f, .6f, 3.9f), new Vector3(0f, .4f, 0f)));
                _initialized = true;
            }
            else if (!_initialized)
            {
                var headAnchor = FindDeepChild(transform, "HeadHitAnchor");
                var head = headAnchor ?? FindDeepChild(transform, "Head");
                var torsoAnchor = FindDeepChild(transform, "TorsoHitAnchor");
                var torso = torsoAnchor ?? FindDeepChild(transform, "Chest");
                var hips = FindDeepChild(transform, "Hips");
                HasBoneHitProxies = head != null && torso != null && hips != null;

                // GLB rest heights: head anchor 1.63m, torso anchor 1.26m, hips 0.94m.
                // Keep the torso top below the head sphere to avoid stealing headshots.
                _hitColliders.Add(AttachSphereProxy(head ?? transform, headAnchor != null ? Vector3.zero
                    : head != null ? new Vector3(0f, 0.07f, 0.01f) : new Vector3(0f, 1.63f, 0.025f)));
                _hitColliders.Add(AttachBoxProxy("TorsoHitProxy", torso ?? transform, new Vector3(0.44f, 0.60f, 0.30f),
                    torsoAnchor != null ? new Vector3(0f, -0.12f, 0f)
                    : torso != null ? new Vector3(0f, -0.18f, 0f) : new Vector3(0f, 1.14f, 0f)));
                _hitColliders.Add(AttachBoxProxy("HipsHitProxy", hips ?? transform, new Vector3(0.38f, 0.78f, 0.28f),
                    hips != null ? new Vector3(0f, -0.46f, 0f) : new Vector3(0f, 0.48f, 0f)));
                _initialized = true;
            }
            foreach (var collider in _hitColliders)
                collider.GetComponent<EnemyHitProxy>().EnemyId = State != null ? State.Id : "";
            _allColliders = GetComponentsInChildren<Collider>(true);
            ResetVisuals();
            if (State != null) transform.position = State.Pos;
            SetHitProxies(false);
            SetVisible(false);
        }

        public void TriggerCapture()
        {
            if (State == null || !State.Active || !State.Captured || State.Dead) return;
            SetHitProxies(false);
            if (_terminal != TerminalVisual.Capture)
            {
                SetVisible(true);
                BeginTerminal(TerminalVisual.Capture);
            }
        }

        public void TriggerHit()
        {
            if (_paused || State == null || !State.IsPresent) return;
            PlayOneShot("hit");
            // Alternate shoulders without touching simulation RNG or the authoritative pose.
            _hitFlinchSide = _hitFlinchSide > 0f ? -1f : 1f;
            _hitFlinchLeft = HitFlinchDuration;
            UpdateCombatPresentation(0f);
        }
        public void TriggerFire()
        {
            if (_paused || State == null || !State.IsPresent) return;
            _visuals?.Fire();
            PlayOneShot("fire");
            _fireRecoilLeft = FireRecoilDuration;
            UpdateCombatPresentation(0f);
        }

        private void Update()
        {
            if (!_paused)
            {
                _visuals?.RestorePose();
                RestoreProxyWorldPose();
            }
        }

        private void LateUpdate()
        {
            if (_physicsPoseDepth > 0 || State == null) return;
            if (_terminal == TerminalVisual.Death)
            {
                _visuals?.ApplyDeathPose(Mathf.Clamp01(_terminalAge / _terminalDuration),
                    _terminalHasClip, _deathSide, _deathCrouch, State.Pos.y);
                return;
            }
            if (!CanPose) return;
            SyncPhysicsPose();
            ApplyPresentationPose();
        }

        private bool CanPose => State != null && State.IsPresent &&
            (State.PhaseLeft <= 0f || State.Encounter == EnemyEncounter.Hasegawa) && _terminal == TerminalVisual.None;

        // Keep existing bone parents/anchor paths, but pin the three proxies to the exact
        // simulation crouch pose before adding render-only lean, flinch and recoil.
        public void SyncPhysicsPose()
        {
            if (!CanPose) return;
            _visuals?.RestorePose();
            transform.position = State.Pos;
            transform.localScale = CastScale;
            for (int i = 0; i < _hitColliders.Count; i++)
            {
                if (_hitColliders[i] == null) continue;
                var proxy = _hitColliders[i].transform;
                proxy.localPosition = _proxyLocalPositions[i];
                proxy.localRotation = Quaternion.identity;
            }
            _visuals?.ApplyPhysicsPose(State.Crouched);
            for (int i = 0; i < _hitColliders.Count; i++)
            {
                if (_hitColliders[i] == null) continue;
                var proxy = _hitColliders[i].transform;
                _proxyWorldPositions[i] = proxy.position;
                _proxyWorldRotations[i] = proxy.rotation;
            }
            _hasPhysicsPose = true;
        }

        private void RestoreProxyWorldPose()
        {
            if (!_hasPhysicsPose || !CanPose) return;
            for (int i = 0; i < _hitColliders.Count; i++)
                if (_hitColliders[i] != null)
                    _hitColliders[i].transform.SetPositionAndRotation(_proxyWorldPositions[i], _proxyWorldRotations[i]);
        }

        private void ApplyPresentationPose()
        {
            _visuals?.RestorePose();
            _visuals?.ApplyPose();
            RestoreProxyWorldPose();
        }

        public void BeginPhysicsPose()
        {
            if (_physicsPoseDepth++ != 0) return;
            _restorePhysicsPose = _visuals != null && !_visuals.PoseApplied;
            SyncPhysicsPose();
        }

        public void EndPhysicsPose()
        {
            if (_physicsPoseDepth <= 0 || --_physicsPoseDepth != 0 || !CanPose) return;
            if (_restorePhysicsPose)
            {
                _visuals?.RestorePose();
                RestoreProxyWorldPose();
            }
            else ApplyPresentationPose();
        }

        public void Sync(float dt, bool paused)
        {
            if (_shuttingDown || this == null) return;
            SetPaused(paused);
            if (State == null || !State.Active || State.Retreated)
            {
                SetHitProxies(false);
                ResetVisuals();
                SetVisible(false);
                return;
            }

            dt = Mathf.Max(0f, dt);
            if (State.Dead || State.Captured)
            {
                SetHitProxies(false);
                var terminal = State.Dead ? TerminalVisual.Death : TerminalVisual.Capture;
                if (_terminal != terminal)
                {
                    SetVisible(true);
                    BeginTerminal(terminal);
                }
                if (_terminalAge >= _terminalDuration)
                {
                    Hide();
                    return;
                }
                if (paused) return;

                if (!_terminalClipStarted) StartTerminalClip();
                // Simulation stops DeathAge during transition/win; visual time must still finish.
                _terminalAge = Mathf.Min(_terminalDuration, _terminalAge + dt);
                float t = Mathf.Clamp01(_terminalAge / _terminalDuration);
                _visuals?.Terminal(t);
                transform.position = State.Pos;
                transform.localScale = CastScale;
                transform.rotation = _terminalRotation;
                if (terminal == TerminalVisual.Capture)
                {
                    float shrink = Mathf.SmoothStep(0f, 1f, t);
                    transform.localScale = CastScale * Mathf.Lerp(1f, 0.04f, shrink);
                    transform.position += Vector3.up * (0.28f * shrink);
                }
                else if (!_visuals.Vehicle)
                {
                    // The clip owns the fall. Never tip an already prone clip a second time.
                    float stumble = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .55f));
                    float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - .60f) / .40f));
                    transform.position += _terminalRotation * new Vector3(_deathSide * .12f * stumble,
                        0f, -.18f * stumble - .035f * settle);
                    transform.rotation = _terminalRotation * Quaternion.Euler(0f, _deathSide * 7f * stumble, 0f);
                }
                if (_terminalAge >= _terminalDuration) Hide();
                return;
            }

            if (_terminal != TerminalVisual.None) ResetVisuals();
            SetHitProxies(State.PhaseLeft <= 0f);
            SetVisible(true);
            if (paused) return;

            transform.position = State.Pos;
            transform.localScale = CastScale;
            if (State.PhaseLeft > 0f && State.Encounter != EnemyEncounter.Hasegawa)
            {
                if (!_recovering)
                {
                    _visuals?.RestorePose();
                    _legacyAnim?.Stop();
                    var death = _legacyAnim != null ? _legacyAnim["death"] : null;
                    if (death != null)
                    {
                        death.time = 0f; death.layer = 0; death.wrapMode = WrapMode.ClampForever;
                        _legacyAnim.Play("death", PlayMode.StopAll);
                    }
                    _recovering = true; _baseClip = _oneShotClip = "";
                }
                return;
            }
            if (_recovering)
            {
                _recovering = false; _legacyAnim?.Stop();
                _visuals?.Reset();
                _baseClip = _oneShotClip = "";
            }
            if (OneShotActive)
            {
                _oneShotAge += dt;
                if (_oneShotAge >= _oneShotDuration)
                {
                    if (_legacyAnim != null) _legacyAnim.Stop(_oneShotClip);
                    _oneShotClip = "";
                }
            }
            bool moving = State.Moving && _oneShotClip != "fire";
            Vector3 moveDelta = _hasPrevPos ? (State.Pos - _prevPos) : Vector3.zero;
            moveDelta.y = 0f;
            _prevPos = State.Pos;
            _hasPrevPos = true;
            Vector3 facing = State.Facing;
            facing.y = 0f;
            if (moving && dt > 0.0001f && moveDelta.sqrMagnitude > 0.00004f)
            {
                // Turn body smoothly toward actual running direction so sprinting enemies don't crab-slide sideways.
                Vector3 moveDir = moveDelta.normalized;
                facing = facing.sqrMagnitude > 0.001f
                    ? Vector3.Slerp(facing.normalized, moveDir, 0.72f)
                    : moveDir;
            }
            Quaternion targetRotation = facing.sqrMagnitude > .001f ? Quaternion.LookRotation(facing) : _defaultRotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Mathf.Min(1f, dt * 10f));
            _visuals?.Tick(State, dt);
            UpdateCombatPresentation(dt);
            bool bladeMelee = State.Role == EnemyRole.Ronin || State.Encounter == EnemyEncounter.BladeOfficer ||
                State.Encounter == EnemyEncounter.SwordMaster || State.Encounter == EnemyEncounter.Hattori;
            PlayBaseClip(moving ? "walk" : bladeMelee ? "idle" : "aim");
            // Sync may precede or follow Update; immediate queries must see exact crouch.
            SyncPhysicsPose();
            _visuals?.RestorePose();
            RestoreProxyWorldPose();
        }

        private void UpdateCombatPresentation(float dt)
        {
            if (State == null || _visuals == null) return;
            _visualCrouch = Mathf.MoveTowards(_visualCrouch, State.Crouched ? 1f : 0f, dt / CoverBlendDuration);
            bool gunner = State.Role != EnemyRole.Ronin && State.Role != EnemyRole.Ninja &&
                State.Role != EnemyRole.Suicide && State.Encounter != EnemyEncounter.BladeOfficer &&
                State.Encounter != EnemyEncounter.SwordMaster && State.Encounter != EnemyEncounter.Hattori &&
                State.Encounter != EnemyEncounter.BioSoldier && State.Encounter != EnemyEncounter.BioLeader;
            float peekTarget = gunner && !State.IsVehicle && !State.Moving && State.Warning > .1f
                ? (State.Dir < 0 ? -1f : 1f) * Mathf.InverseLerp(.1f, 1f, State.Warning) : 0f;
            _visualPeekOffset = Mathf.Lerp(_visualPeekOffset, peekTarget, 1f - Mathf.Exp(-dt * 4f / CoverBlendDuration));
            _hitFlinchLeft = Mathf.Max(0f, _hitFlinchLeft - dt);
            _fireRecoilLeft = Mathf.Max(0f, _fireRecoilLeft - dt);
            float hit = _hitFlinchLeft / HitFlinchDuration;
            float fire = _fireRecoilLeft / FireRecoilDuration;
            float sway = Mathf.Sin((1f - hit) * Mathf.PI * 2f) * hit * hit;
            _visuals.SetCombatPresentation(Mathf.SmoothStep(0f, 1f, _visualCrouch), _visualPeekOffset,
                hit * hit * hit, sway, _hitFlinchSide, gunner ? fire * fire : 0f);
        }

        private void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _visuals?.RestorePose();
            RestoreProxyWorldPose();
            _paused = paused;
            if (_shuttingDown || _legacyAnim == null) return;
            if (paused)
            {
                for (int i = 0; i < _animationStateNames.Length; i++)
                {
                    // AnimationState wrappers can outlive their native owner during teardown.
                    var state = _legacyAnim[_animationStateNames[i]];
                    if (state == null) continue;
                    _pausedStates[i] = new AnimationSnapshot
                    {
                        Speed = state.speed, Time = state.time, Weight = state.weight, Enabled = state.enabled
                    };
                }
            }
            // Also freeze crossfade weights, which state.speed alone does not stop.
            _legacyAnim.enabled = !paused;
            for (int i = 0; i < _animationStateNames.Length; i++)
            {
                var state = _legacyAnim[_animationStateNames[i]];
                if (state == null) continue;
                var snapshot = _pausedStates[i];
                state.enabled = snapshot.Enabled;
                state.time = snapshot.Time;
                state.weight = snapshot.Weight;
                state.speed = paused ? 0f : snapshot.Speed;
            }
            if (paused && _legacyAnim != null && gameObject.activeSelf) _legacyAnim.Sample();
            RestoreProxyWorldPose();
        }

        private void PlayBaseClip(string clipName)
        {
            if (_legacyAnim == null || _paused) return;
            if (!_legacyAnim.enabled) _legacyAnim.enabled = true;
            if (_legacyAnim.GetClip(clipName) == null) clipName = "idle";
            if (_legacyAnim.GetClip(clipName) == null || (_baseClip == clipName && _legacyAnim.IsPlaying(clipName))) return;
            var state = _legacyAnim[clipName];
            if (state == null) return;
            state.time = 0f;
            state.wrapMode = WrapMode.Loop;
            state.layer = 0;
            // A stopped Animation has no base pose to fade from; start it explicitly.
            if (_baseClip.Length > 0 && _legacyAnim.IsPlaying(_baseClip))
                _legacyAnim.CrossFade(clipName, 0.10f, PlayMode.StopSameLayer);
            else
                _legacyAnim.Play(clipName, PlayMode.StopSameLayer);
            _baseClip = clipName;
        }

        private void PlayOneShot(string clipName)
        {
            if (_paused || State == null || !State.IsPresent) return;
            if (clipName == "fire" && _oneShotClip == "hit") return;
            if (_legacyAnim == null || _legacyAnim.GetClip(clipName) == null) return;
            if (_terminal != TerminalVisual.None) ResetVisuals();
            SetVisible(true);
            bool bladeMelee = State.Role == EnemyRole.Ronin || State.Encounter == EnemyEncounter.BladeOfficer ||
                State.Encounter == EnemyEncounter.SwordMaster || State.Encounter == EnemyEncounter.Hattori;
            PlayBaseClip(clipName == "fire" ? (bladeMelee ? "idle" : "aim")
                : State.Moving ? "walk" : bladeMelee ? "idle" : "aim");
            var state = _legacyAnim[clipName];
            state.time = 0f;
            state.wrapMode = WrapMode.Once;
            state.layer = 1;
            // Sparse fire/hit curves override keyed bones; locomotion supplies the rest.
            _legacyAnim.CrossFade(clipName, 0.04f, PlayMode.StopSameLayer);
            _oneShotClip = clipName;
            _oneShotAge = 0f;
            _oneShotDuration = Mathf.Max(0.01f, state.length);
        }

        private void BeginTerminal(TerminalVisual terminal)
        {
            _terminal = terminal;
            _visuals?.RestorePose();
            _terminalAge = 0f;
            _terminalRotation = transform.rotation;
            _deathSide = _hitFlinchSide != 0f ? _hitFlinchSide : State != null && State.Dir < 0 ? -1f : 1f;
            _deathCrouch = Mathf.SmoothStep(0f, 1f, _visualCrouch);
            _oneShotClip = _baseClip = "";
            var clip = _legacyAnim != null ? _legacyAnim.GetClip(terminal == TerminalVisual.Death ? "death" : "capture") : null;
            _terminalHasClip = clip != null;
            _terminalDuration = terminal == TerminalVisual.Death
                ? Mathf.Max(_visuals.Vehicle ? 1.3f : 1.05f, clip != null ? clip.length + 0.22f : 0f)
                : Mathf.Max(0.55f, clip != null ? clip.length : 0f);
            _terminalClipStarted = false;
            if (!_paused) StartTerminalClip();
        }

        private void StartTerminalClip()
        {
            _terminalClipStarted = true;
            if (_legacyAnim == null) return;
            _legacyAnim.Stop();
            if (!_terminalHasClip) return;
            string clipName = _terminal == TerminalVisual.Death ? "death" : "capture";
            var state = _legacyAnim[clipName];
            state.time = 0f;
            state.wrapMode = WrapMode.ClampForever;
            state.layer = 0;
            _legacyAnim.Play(clipName, PlayMode.StopAll);
            _legacyAnim.Sample();
        }

        private void SetHitProxies(bool enabled)
        {
            foreach (var collider in _allColliders)
            {
                if (collider == null) continue;
                bool hittable = enabled && _hitColliders.Contains(collider);
                if (collider.enabled != hittable) collider.enabled = hittable;
            }
            HitProxiesEnabled = enabled && _hitColliders.Count == 3;
        }

        private void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        private void Hide()
        {
            if (_legacyAnim != null && (gameObject.activeSelf || _terminalClipStarted || _baseClip.Length > 0 || OneShotActive))
                _legacyAnim.Stop();
            _baseClip = _oneShotClip = "";
            _terminalClipStarted = false;
            transform.localScale = CastScale;
            SetHitProxies(false);
            SetVisible(false);
        }

        private void ResetVisuals()
        {
            _visuals?.Reset();
            Hide();
            _terminal = TerminalVisual.None;
            _recovering = false;
            _terminalAge = _oneShotAge = 0f;
            _terminalClipStarted = false;
            _hasPrevPos = false;
            _hasPhysicsPose = false;
            _physicsPoseDepth = 0;
            _restorePhysicsPose = false;
            _visualCrouch = State != null && State.Crouched ? 1f : 0f;
            _visualPeekOffset = _hitFlinchLeft = _hitFlinchSide = _fireRecoilLeft = 0f;
            for (int i = 0; i < _hitColliders.Count; i++)
                if (_hitColliders[i] != null)
                {
                    _hitColliders[i].transform.localPosition = _proxyLocalPositions[i];
                    _hitColliders[i].transform.localRotation = Quaternion.identity;
                }
            transform.rotation = _defaultRotation;
        }

        private void OnApplicationQuit() => _shuttingDown = true;

        private void OnDestroy() => _visuals?.Dispose();

        private SphereCollider AttachSphereProxy(Transform parent, Vector3 offset)
        {
            var go = CreateProxy("HeadHitProxy", parent, offset, true);
            var col = go.AddComponent<SphereCollider>();
            // Unity spheres use the largest scale axis; a broad tunic must not steal headshots.
            var bodyScale = _visuals != null ? _visuals.BodyScale : Vector3.one;
            col.radius = 0.17f / Mathf.Max(bodyScale.x, Mathf.Max(bodyScale.y, bodyScale.z));
            col.enabled = false;
            return col;
        }

        private BoxCollider AttachBoxProxy(string name, Transform parent, Vector3 size, Vector3 offset)
        {
            var go = CreateProxy(name, parent, offset, false);
            var col = go.AddComponent<BoxCollider>();
            col.size = size;
            col.enabled = false;
            return col;
        }

        private GameObject CreateProxy(string name, Transform parent, Vector3 offset, bool headshot)
        {
            var go = new GameObject(name);
            go.layer = gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;
            var proxy = go.AddComponent<EnemyHitProxy>();
            proxy.EnemyId = State != null ? State.Id : "";
            proxy.IsHeadshot = headshot;
            _proxyLocalPositions[_hitColliders.Count] = offset;
            return go;
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform child in parent)
            {
                var found = FindDeepChild(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
