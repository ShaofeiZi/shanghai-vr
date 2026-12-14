using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.XR;
using UnityEngine.Scripting;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Input;

namespace ShanghaiVR
{
#if UNITY_EDITOR
    [UnityEditor.XR.OpenXR.Features.OpenXRFeature(
        UiName = "Shanghai VR PICO 4 Ultra Controller",
        BuildTargetGroups = new[] { UnityEditor.BuildTargetGroup.Android },
        Company = "ShanghaiVR",
        Desc = "PICO 4 Ultra controller bindings for the XR-standard input layout.",
        OpenxrExtensionStrings = "XR_BD_controller_interaction",
        Version = "1.0.0",
        Category = UnityEditor.XR.OpenXR.Features.FeatureCategory.Interaction,
        FeatureId = "com.shanghaivr.openxr.pico4ultra")]
#endif
    public class Pico4UltraInteractionProfile : OpenXRInteractionFeature
    {
        [Preserve, InputControlLayout(displayName = "PICO 4 Ultra", commonUsages = new[] { "LeftHand", "RightHand" })]
        public class PicoTouchController : OculusTouchControllerProfile.OculusTouchController { }

        protected override void RegisterDeviceLayout()
        {
            InputSystem.RegisterLayout<PicoTouchController>(matches: new InputDeviceMatcher()
                .WithInterface(XRUtilities.InterfaceMatchAnyVersion).WithProduct("Shanghai PICO Touch.*"));
        }

        protected override void UnregisterDeviceLayout() => InputSystem.RemoveLayout(nameof(PicoTouchController));

        protected override void RegisterActionMapsWithRuntime()
        {
            // Runtime profile and extension names follow PICO's published OpenXR bindings.
            foreach (var profile in new[] {
                "/interaction_profiles/bytedance/pico4s_controller",
                "/interaction_profiles/bytedance/pico4_controller" })
            {
                AddActionMap(new ActionMapConfig
                {
                    name = profile.EndsWith("pico4s_controller") ? "pico4ultra" : "pico4",
                    localizedName = profile.EndsWith("pico4s_controller") ? "Shanghai PICO Touch Ultra" : "Shanghai PICO Touch 4",
                    desiredInteractionProfile = profile,
                    manufacturer = "PICO",
                    deviceInfos = new List<DeviceConfig>
                    {
                        new DeviceConfig { characteristics = InputDeviceCharacteristics.Left | InputDeviceCharacteristics.Controller |
                            InputDeviceCharacteristics.TrackedDevice | InputDeviceCharacteristics.HeldInHand, userPath = "/user/hand/left" },
                        new DeviceConfig { characteristics = InputDeviceCharacteristics.Right | InputDeviceCharacteristics.Controller |
                            InputDeviceCharacteristics.TrackedDevice | InputDeviceCharacteristics.HeldInHand, userPath = "/user/hand/right" }
                    },
                    actions = new List<ActionConfig>
                    {
                        Action(profile, "devicePose", ActionType.Pose, "Device", "/input/grip/pose"),
                        Action(profile, "pointer", ActionType.Pose, "Pointer", "/input/aim/pose"),
                        Action(profile, "trigger", ActionType.Axis1D, "Trigger", "/input/trigger/value"),
                        Action(profile, "triggerPressed", ActionType.Binary, "TriggerButton", "/input/trigger/value"),
                        Action(profile, "grip", ActionType.Axis1D, "Grip", "/input/squeeze/value"),
                        Action(profile, "gripPressed", ActionType.Binary, "GripButton", "/input/squeeze/value"),
                        Action(profile, "thumbstick", ActionType.Axis2D, "Primary2DAxis", "/input/thumbstick"),
                        Action(profile, "thumbstickClicked", ActionType.Binary, "Primary2DAxisClick", "/input/thumbstick/click"),
                        Action(profile, "primaryButton", ActionType.Binary, "PrimaryButton", "/input/x/click", "/input/a/click"),
                        Action(profile, "secondaryButton", ActionType.Binary, "SecondaryButton", "/input/y/click", "/input/b/click"),
                        Action(profile, "haptic", ActionType.Vibrate, "Haptic", "/output/haptic"),
                    }
                });
            }
        }

        private static ActionConfig Action(string profile, string name, ActionType type, string usage, string left, string right = null)
        {
            var bindings = new List<ActionBinding>();
            if (right == null) bindings.Add(new ActionBinding { interactionPath = left, interactionProfileName = profile });
            else
            {
                bindings.Add(new ActionBinding { interactionPath = left, interactionProfileName = profile, userPaths = new List<string> { "/user/hand/left" } });
                bindings.Add(new ActionBinding { interactionPath = right, interactionProfileName = profile, userPaths = new List<string> { "/user/hand/right" } });
            }
            return new ActionConfig { name = name, localizedName = name, type = type, usages = new List<string> { usage }, bindings = bindings };
        }
    }
}
