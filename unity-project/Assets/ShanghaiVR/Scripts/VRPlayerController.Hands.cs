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
                    _weaponVisuals?.SetScopeActive(false, false);
                    return;
                }
#endif
                _effects?.Aim(Vector3.zero, Vector3.back, Vector3.zero, false, false, _shotPath, 0);
                _weaponVisuals?.SetScopeActive(false, false);
                return;
            }
            // Resolve the shot/reticle from the un-recoiled aim first, then layer the purely
            // visual recoil/reload offset onto the rendered weapon transforms afterwards.
            aim = ApplyTwoHandStabilization(aim);
            UpdateAimPreviewCached(aim);
            ApplyAimPose(aim, true);
            bool ads = Sim.Phase == GamePhase.Playing && !SafetyPaused && Sim.Equipment == EquipmentType.Rifle && _rifleAdsActive;
            _weaponVisuals?.SetScopeActive(ads, ads);
            if (ads) _weaponVisuals?.AlignScopeCamera(AimPoint);
        }

        private static bool SupportsTwoHandStabilization(EquipmentType equipment)
        {
            return equipment == EquipmentType.Gun || equipment == EquipmentType.Rifle ||
                equipment == EquipmentType.MachineGun || equipment == EquipmentType.Rocket;
        }

        public bool TwoHandStabilized { get; private set; }

        private Pose ApplyTwoHandStabilization(Pose rightAim)
        {
            bool canBrace = Sim != null && Sim.Phase == GamePhase.Playing && !SafetyPaused &&
                !_leftGrenadeHeld && LeftController != null && _leftInput.Tracked &&
                SupportsTwoHandStabilization(Sim.Equipment);
            if (!canBrace)
            {
                _twoHandStabilized = false;
                _hasStabilizedAim = false;
                _stabilizedFrame = -1;
                return rightAim;
            }

            Vector3 foregrip = rightAim.position + rightAim.rotation * new Vector3(0f, 0.02f, 0.24f);
            bool engaged = (LeftController.position - foregrip).sqrMagnitude <= 0.24f * 0.24f;
            TwoHandStabilized = engaged;
            if (!engaged)
            {
                _twoHandStabilized = false;
                _hasStabilizedAim = false;
                _stabilizedFrame = -1;
                return rightAim;
            }

            if (!_twoHandStabilized)
                SendHaptics(_leftInput.Device, 0.14f, 0.03f);
            _twoHandStabilized = true;

            if (!_hasStabilizedAim)
            {
                _stabilizedAimRot = rightAim.rotation;
                _hasStabilizedAim = true;
                _stabilizedFrame = Time.frameCount;
            }
            else if (_stabilizedFrame != Time.frameCount)
            {
                float alpha = 1f - Mathf.Exp(-18f * Mathf.Max(0.001f, Time.unscaledDeltaTime));
                _stabilizedAimRot = Quaternion.Slerp(_stabilizedAimRot, rightAim.rotation, alpha);
                _stabilizedFrame = Time.frameCount;
            }
            return new Pose(rightAim.position, _stabilizedAimRot);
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
            if (includeVisualKick && (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Paused) && !SafetyPaused &&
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
            bool canUseLeftGrenade = Sim.IsWeaponAvailable(EquipmentType.Grenade) && (Sim.CheatNoReload || Sim.GrenadeCount > 0);
            if (pressed && Sim.Equipment != EquipmentType.Grenade)
            {
                if (canUseLeftGrenade)
                {
                    _leftGrenadeHeld = true;
                    _leftMotion.Clear();
                    SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), .14f, .035f);
                }
                else
                {
                    SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), .15f, .04f);
                    GetComponent<ShanghaiVRHud>()?.NotifyNoGrenade();
                }
            }
            if (!_leftGrenadeHeld) return;
            if (Sim.Equipment == EquipmentType.Grenade || !canUseLeftGrenade)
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
            bool blocked = throwShot.Blocked;
            CancelLeftGrenade();
            if (blocked)
            {
                // Never fail silently: the player must learn why nothing left the hand.
                GetComponent<ShanghaiVRHud>()?.NotifyGrenadeBlocked();
                SendHaptics(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), .22f, .05f);
                return;
            }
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
            // Lofted default arc: a relaxed release from behind chest-high cover clears the sandbags in front of the
            // player instead of hitting them. A real throwing motion still dominates through recentVelocity.
            Vector3 velocity = recentVelocity * 1.05f + forward * 2.6f + Vector3.up * 2.6f;
            if (recentVelocity.sqrMagnitude < .12f) velocity += forward * 1.6f;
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
    }
}
