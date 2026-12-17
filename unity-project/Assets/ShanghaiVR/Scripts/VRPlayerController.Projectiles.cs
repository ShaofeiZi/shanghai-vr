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
            TickPendingBlasts(dt);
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
                    // Left-hand shield parry: swat or hold left grip near an incoming grenade/rocket to deflect it back!
                    if (p.Hostile && !p.Shuriken && TryParryProjectile(i, ref p, p.Position, hit.Point))
                    {
                        _projectiles[i] = p;
                        break;
                    }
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

        private bool TryParryProjectile(int index, ref Projectile p, Vector3 from, Vector3 to)
        {
            if (LeftController == null || !_leftInput.Tracked || _leftGrenadeHeld) return false;
            Vector3 hand = LeftController.position;
            Vector3 seg = to - from;
            float t = seg.sqrMagnitude < 0.000001f ? 0f : Mathf.Clamp01(Vector3.Dot(hand - from, seg) / seg.sqrMagnitude);
            Vector3 closest = from + seg * t;
            float radius = (_leftInput.Grip || _leftInput.Trigger) ? 0.95f : 0.55f;
            if ((closest - hand).sqrMagnitude > radius * radius) return false;

            p.Hostile = false;
            p.Shooter = null;
            p.ShooterId = null;
            p.Age = 0f;
            p.Travelled = 0f;
            p.Position = closest;

            Vector3 returnVel = LeftController.forward * 14f + Vector3.up * 3.2f;
            EnemyState bestEnemy = null;
            float bestDistSq = float.PositiveInfinity;
            foreach (var enemy in Sim.Enemies)
            {
                if (enemy.Wave != Sim.RouteIndex || !enemy.IsPresent) continue;
                float d = (enemy.Pos - closest).sqrMagnitude;
                if (d < bestDistSq) { bestDistSq = d; bestEnemy = enemy; }
            }
            if (bestEnemy != null)
            {
                Vector3 target = bestEnemy.Pos + Vector3.up * 0.9f;
                Vector3 delta = target - closest;
                if (p.Rocket) returnVel = delta.normalized * 26f;
                else
                {
                    float flight = Mathf.Clamp(delta.magnitude / 13.5f, 0.45f, 1.8f);
                    returnVel = delta / flight + Vector3.up * (4.905f * flight);
                }
            }
            p.Velocity = returnVel;
            _effects?.HideProjectile(index);
            _effects?.Projectile(index, p.Position, p.Velocity, p.Rocket, false, false);
            _effects?.Impact(closest, returnVel.normalized, false, ImpactKind.Metal);
            SendHaptics(_leftInput.Device, 0.85f, 0.09f);
            GetComponent<ShanghaiVRHud>()?.NotifyParry();
            return true;
        }

        private void TickPendingBlasts(float dt)
        {
            for (int i = 0; i < _pendingBlasts.Length; i++)
            {
                if (!_pendingBlasts[i].Active) continue;
                _pendingBlasts[i].Delay -= dt;
                if (_pendingBlasts[i].Delay > 0f) continue;
                var b = _pendingBlasts[i];
                _pendingBlasts[i].Active = false;
                Explode(b.Center, b.Radius, b.Damage, false, b.CarBlast);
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

        private void Explode(Vector3 center, float radius, int damage, bool hostile, bool carBlastSource = false)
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
            bool damagedEnemy = Sim.ApplyExplosion(center, radius, damage, _blastVisible.ToArray(), carBlastSource);
            if (damagedEnemy) _effects?.ConfirmHit(center, Vector3.up);
            bool prevInExplosion = _inExplosion;
            _inExplosion = true;
            DamageRouteProps(center, radius, damage);
            _inExplosion = prevInExplosion;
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

        internal void ExplodeRouteProp(Vector3 center, float radius, int damage, bool carBlastSource = false)
        {
            if (RouteEncounter == null || !RouteEncounter.CanInteract) return;
            if (_inExplosion)
            {
                int queued = 0;
                for (int i = 0; i < _pendingBlasts.Length; i++) if (_pendingBlasts[i].Active) queued++;
                for (int i = 0; i < _pendingBlasts.Length; i++)
                {
                    if (_pendingBlasts[i].Active) continue;
                    _pendingBlasts[i] = new PendingBlast
                    {
                        Active = true, Delay = 0.14f * (1 + queued), Center = center, Radius = radius, Damage = damage, CarBlast = carBlastSource
                    };
                    return;
                }
            }
            Explode(center, radius, damage, false, carBlastSource);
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
            {
                ResetWeaponFeel();
                for (int i = 0; i < _projectiles.Length; i++) _projectiles[i] = default;
                for (int i = 0; i < _pendingBlasts.Length; i++) _pendingBlasts[i] = default;
            }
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
    }
}
