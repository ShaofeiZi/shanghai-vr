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
    public partial class VRPlayerController
    {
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
                if (explosive && shot.Blocked) return;
                int slot = explosive ? FreeProjectileSlot() : -1;
                if (explosive && slot < 0) return;
                // Explosives apply damage only on impact, never direct damage plus blast damage.
                int interruptsBefore = Sim.TacticalInterrupts;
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
                        bool interrupted = Sim.TacticalInterrupts > interruptsBefore;
                        if (interrupted)
                            SendHaptics(rightDev, Mathf.Min(1f, FireHapticAmplitude(Sim.Equipment) + 0.22f), 0.08f);
                        if (headshot)
                        {
                            hud?.PlayHeadshot();
                            _spatialAudio?.PlayHeadshotDing(shot.Point);
                            SendHaptics(rightDev, Mathf.Min(1f, FireHapticAmplitude(Sim.Equipment) + 0.18f), 0.06f);
                            if (killed && !interrupted) hud?.NotifyHeadshotKill();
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
            float stab = _twoHandStabilized ? 0.55f : 1f;
            _recoilVelocity += kick * stab * RecoilImpulseGain;
            _recoilPitch = Mathf.Max(_recoilPitch + pitch * stab, -MaxRecoilPitch);
            if (roll != 0f) _recoilRoll = Mathf.Clamp(_recoilRoll + roll * stab, -MaxRecoilRoll, MaxRecoilRoll);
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

        private void ResetWeaponFeel()
        {
            _recoilKick = 0f;
            _recoilVelocity = 0f;
            _recoilPitch = 0f;
            _recoilRoll = 0f;
            _reloadTilt = 0f;
            _reloadDip = 0f;
            _reloadHapticAt = -1f;
            _weaponVisuals?.SetBoltKick(0f);
        }

        // Zero-GC per-frame integration of the recoil spring and reload tilt/dip.
        private void TickWeaponFeel(float delta, float unscaledDelta)
        {
            if (Sim == null || SafetyPaused || (Sim.Phase != GamePhase.Playing && Sim.Phase != GamePhase.Paused))
            {
                ResetWeaponFeel();
                return;
            }
            if (Sim.Phase == GamePhase.Paused)
            {
                _reloadHapticAt = -1f;
                if (unscaledDelta <= 0f || float.IsNaN(unscaledDelta) || float.IsInfinity(unscaledDelta)) return;
                float udt = Mathf.Min(unscaledDelta, .05f);
                _recoilVelocity = 0f;
                _recoilKick = Mathf.MoveTowards(_recoilKick, 0f, udt * .35f);
                _weaponVisuals?.SetBoltKick(Mathf.Clamp01(_recoilKick / .024f));
                float pausedDecay = Mathf.Exp(-RecoilAngleDecay * udt);
                _recoilPitch *= pausedDecay;
                _recoilRoll *= pausedDecay;
                if (Mathf.Abs(_recoilPitch) < .01f) _recoilPitch = 0f;
                if (Mathf.Abs(_recoilRoll) < .01f) _recoilRoll = 0f;
                _reloadTilt = Mathf.MoveTowards(_reloadTilt, 0f, udt * 210f);
                _reloadDip = Mathf.MoveTowards(_reloadDip, 0f, udt * .34f);
                return;
            }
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
                if (!SafetyPaused && Sim.Phase == GamePhase.Playing && RefreshSafety())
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
    }
}
