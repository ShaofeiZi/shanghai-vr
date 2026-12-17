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

            // Compute realistic hit chance based on role, distance, suppression, movement, player dodge, and difficulty.
            float baseAcc = ctrl.State.Role == EnemyRole.Sniper ? 0.86f
                : ctrl.State.Encounter == EnemyEncounter.Hasegawa ? 0.82f
                : ctrl.State.Role == EnemyRole.Boss || ctrl.State.Role == EnemyRole.Officer ? 0.76f
                : ctrl.State.Role == EnemyRole.MachineGunner || ctrl.State.Role == EnemyRole.ArmoredCar ? 0.62f
                : 0.72f;
            float distPenalty = Mathf.Clamp01((dist - 10f) / 24f) * 0.18f;
            float suppPenalty = ctrl.State.Suppression * 0.25f;
            float movePenalty = ctrl.State.Moving ? 0.10f : 0f;
            float dodgePenalty = Mathf.Clamp01(_headDodgeSpeed / 1.35f) * 0.28f;
            float diffScale = Sim.Difficulty == GameDifficulty.Casual ? 0.72f
                : Sim.Difficulty == GameDifficulty.Veteran ? 1.22f : 1f;
            float hitChance = Mathf.Clamp((baseAcc - distPenalty - suppPenalty - movePenalty - dodgePenalty) * diffScale, 0.22f, 0.94f);

            _enemyFireSeed = unchecked(_enemyFireSeed * 1664525 + 1013904223);
            float roll = ((_enemyFireSeed >> 8) & 0xFFFF) / 65535f;
            bool willHit = roll <= hitChance;

            Vector3 shotDir = dir / dist;
            float traceDist = dist;
            if (!willHit)
            {
                // Deflect tracer cleanly past the player's head so misses feel tense and dodgeable.
                _enemyFireSeed = unchecked(_enemyFireSeed * 1664525 + 1013904223);
                float yaw = ((((_enemyFireSeed >> 8) & 1) == 0) ? -1f : 1f) * (2.6f + (((_enemyFireSeed >> 12) & 0xFF) / 255f) * 3.2f);
                float pitch = -1.2f + (((_enemyFireSeed >> 20) & 0xFF) / 255f) * 3.4f;
                shotDir = (Quaternion.Euler(pitch, yaw, 0f) * shotDir).normalized;
                traceDist = Mathf.Min(ShotRange, dist + 14f);
            }

            // NonAlloc results are unordered. Exclude the shooter before choosing the nearest blocker.
            bool blocked = TryNearestHit(new Ray(from, shotDir), traceDist, ctrl.transform, ev.EnemyId,
                out var hit, out bool overflow);
            _effects?.Flash(from, shotDir);
            // 3D spatial enemy gunshot from the live muzzle: vehicles thud, snipers crack, rifles pop.
            _spatialAudio?.PlayAt(ctrl.State.IsVehicle ? "sfx_heavy" :
                ctrl.State.Role == EnemyRole.Sniper ? "sfx_rifle" : "sfx_pistol", from, 0.80f);
            if (!overflow) _effects?.Tracer(from, blocked ? hit.point : from + shotDir * traceDist, true);
            if (blocked) _effects?.Impact(hit.point, hit.normal);
            if (!willHit || blocked || overflow) return;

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
                !_enemyControllers.TryGetValue(ev.EnemyId, out var ctrl) || ctrl.State == null || !ctrl.State.IsPresent) return;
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
    }
}
