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
            private bool _gripReady;
            private bool _stickClick;

            public void Invalidate()
            {
                Ready = Trigger = Grip = Secondary = PrimaryPressed = SecondaryPressed = TriggerPressed =
                    GripPressed = GripReleased = StickPressed = false;
                GripSampleValid = SecondarySampleLost = false;
                _primary = _secondary = _trigger = _grip = _gripReady = _stickClick = false;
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
                    grip |= gripAmount >= (_grip ? 0.28f : 0.48f);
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
                if (!Ready)
                {
                    GripSampleValid = gripValid;
                    // Reconnected or resumed controls must first report a full neutral valid sample.
                    if (gripValid && !primary && !secondary && !trigger && !grip && !stickClick && stick.sqrMagnitude < 0.0625f)
                    {
                        Ready = true;
                        _gripReady = true;
                    }
                    return;
                }

                PrimaryPressed = primary && !_primary;
                SecondaryPressed = secondary && !_secondary;
                Secondary = secondary;
                TriggerPressed = trigger && !_trigger;
                StickPressed = stickClick && !_stickClick;
                _primary = primary;
                _secondary = secondary;
                _trigger = Trigger = trigger;
                _stickClick = stickClick;
                Stick = stick;

                if (!gripValid)
                {
                    // Unknown grip sample only invalidates grip; other buttons, trigger, and stick keep working.
                    GripSampleValid = false;
                    _gripReady = false;
                    _grip = Grip = false;
                    return;
                }
                GripSampleValid = true;
                if (!_gripReady)
                {
                    // After a missing grip sample, grip must first report a valid neutral sample before rearming.
                    if (!grip) _gripReady = true;
                    _grip = Grip = false;
                    return;
                }

                GripPressed = grip && !_grip;
                GripReleased = !grip && _grip;
                _grip = Grip = grip;
            }

            private static bool ReadButton(InputDevice device, InputFeatureUsage<bool> usage)
            {
                return device.TryGetFeatureValue(usage, out bool pressed) && pressed;
            }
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
#if UNITY_ANDROID && !UNITY_EDITOR
            // PICO 4 Ultra OpenXR Fixed Foveated Rendering (FFR): sharp foveal center with GPU fill-rate savings.
            _displaySubsystems.Clear();
            SubsystemManager.GetInstances(_displaySubsystems);
            foreach (var display in _displaySubsystems)
            {
                if (!display.running) continue;
                display.foveatedRenderingLevel = 0.65f;
            }
#endif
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
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            ClearDuelSlowMo();
            ResetWeaponFeel();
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
            _rifleAdsActive = false;
            _weaponVisuals?.SetScopeActive(false, false);
            _rightInput.Invalidate();
            _leftInput.Invalidate();
            _snapLatched = true;
            _weaponLatched = true;
            _reticleLatched = true;
            _cheatLatched = true;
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
            if (DispatchPrimaryInput()) return;
            AdjustReticleInput();
            if (Sim.Phase == GamePhase.Ready || Sim.Phase == GamePhase.Paused)
            {
                if (DispatchStickClick()) return;
                BrowseMissions();
                HandleMenuNavigation();
                return;
            }
            if (SafetyPaused || Sim.Phase != GamePhase.Playing)
            {
                _rifleAdsActive = false;
                _weaponVisuals?.SetScopeActive(false, false);
                return;
            }
            UpdateRifleAdsInput(rightDev);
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

        private void UpdateRifleAdsInput(InputDevice rightDev)
        {
            if (SafetyPaused || Sim == null || Sim.Phase != GamePhase.Playing ||
                Sim.Equipment != EquipmentType.Rifle || !_rightInput.Tracked || !_rightInput.GripSampleValid)
            {
                if (_rifleAdsActive)
                {
                    _rifleAdsActive = false;
                    _weaponVisuals?.SetScopeActive(false, false);
                }
                return;
            }
            if (_rightInput.Ready && _rightInput.GripPressed)
            {
                _rifleAdsActive = !_rifleAdsActive;
                _weaponVisuals?.SetScopeActive(_rifleAdsActive, _rifleAdsActive);
                if (_rifleAdsActive) _weaponVisuals?.AlignScopeCamera(AimPoint);
                SendHaptics(rightDev, 0.14f, 0.025f);
            }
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

        private bool DispatchPrimaryInput()
        {
            if (!_rightInput.PrimaryPressed && !_leftInput.PrimaryPressed) return false;
            if (Sim.Phase == GamePhase.Ready || Sim.Phase == GamePhase.Paused) ConfirmMenuSelection();
            else if (Sim.Phase == GamePhase.Won)
            {
                if (!SafetyPaused && RefreshSafety()) SendHaptics(_rightInput.Device, 0.22f, 0.035f);
                QuitGame();
                OpenMenuPage(MenuPage.ConfirmNewCampaign);
            }
            else if (Sim.Phase == GamePhase.Lost)
            {
                RestartGame();
                if (!SafetyPaused && RefreshSafety() && Sim.Phase == GamePhase.Playing)
                    SendHaptics(_rightInput.Device, 0.22f, 0.035f);
            }
            else if (Sim.Phase == GamePhase.Playing && !SafetyPaused)
            {
                if (Sim.NextEquipment(1)) { _rifleAdsActive = false; SendHaptics(_rightInput.Device, 0.18f, 0.03f); }
                if (Sim.Equipment == EquipmentType.Grenade) CancelLeftGrenade();
                SyncEquipmentVisuals();
                _weaponLatched = true;
            }
            return true;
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
                    bool fromActivePhase = Sim != null &&
                        (Sim.Phase == GamePhase.Playing || Sim.Phase == GamePhase.Paused ||
                         Sim.Phase == GamePhase.Lost || Sim.Phase == GamePhase.Won ||
                         Sim.Phase == GamePhase.Transition);
                    bool allowBackFeedback = fromActivePhase && !SafetyPaused;
                    QuitGame();
                    _secondaryLongUsed = true;
                    if (allowBackFeedback && Sim != null && Sim.Phase == GamePhase.Ready &&
                        !SafetyPaused && RefreshSafety())
                    {
                        SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                        GetComponent<ShanghaiVRHud>()?.PlayMenuBack();
                    }
                }
                return true;
            }
            bool shortPress = _secondaryDownAt >= 0f && !_secondaryLongUsed;
            _secondaryDownAt = -1f;
            _secondaryLongUsed = false;
            if (shortPress)
            {
                if (Sim != null && Sim.Phase == GamePhase.Ready && CurrentMenuPage != MenuPage.Home)
                {
                    OpenMenuPage(MenuPage.Home);
                    if (!SafetyPaused) SendHaptics(_rightInput.Device, 0.14f, 0.025f);
                    GetComponent<ShanghaiVRHud>()?.PlayMenuBack();
                }
                else TogglePause();
            }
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
            if (!_leftInput.Ready || CurrentMenuPage == MenuPage.ConfirmSwitchMission) return;
            Vector2 stick = _leftInput.Stick;
            if (Mathf.Abs(stick.x) < 0.25f) _snapLatched = false;
            if (_snapLatched || Mathf.Abs(stick.x) < 0.7f || Mathf.Abs(stick.y) > 0.5f) return;
            SelectMission(stick.x > 0f ? 1 : -1);
            _snapLatched = true;
        }

        private void HandleMenuNavigation()
        {
            if (_rightInput.Ready)
            {
                Vector2 stick = _rightInput.Stick;
                if (Mathf.Abs(stick.y) < 0.25f) _cheatLatched = false;
                if (!_cheatLatched && Mathf.Abs(stick.y) >= 0.65f && Mathf.Abs(stick.x) <= 0.5f)
                {
                    MoveMenuCursor(stick.y > 0f ? -1 : 1);
                    _cheatLatched = true;
                }
            }
            if (_rightInput.TriggerPressed)
                ConfirmMenuSelection();
        }

        private void CycleWeaponStick()
        {
            if (!_rightInput.Ready) return;
            Vector2 stick = _rightInput.Stick;
            if (Mathf.Abs(stick.y) < 0.25f) _weaponLatched = false;
            if (_weaponLatched || Mathf.Abs(stick.y) < 0.7f || Mathf.Abs(stick.x) > 0.5f) return;
            if (Sim.NextEquipment(stick.y > 0f ? 1 : -1)) { _rifleAdsActive = false; SendHaptics(_rightInput.Device, 0.18f, 0.03f); }
            if (Sim.Equipment == EquipmentType.Grenade) CancelLeftGrenade();
            _weaponLatched = true;
            SyncEquipmentVisuals();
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
