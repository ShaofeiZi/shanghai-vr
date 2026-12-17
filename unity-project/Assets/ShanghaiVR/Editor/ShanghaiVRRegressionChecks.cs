#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.OpenXR.Features;

namespace ShanghaiVR.EditorTools
{
    public static class ShanghaiVRRegressionChecks
    {
        public static void Validate()
        {
            ValidatePicoInputBindings();
            ValidateHandInputEdges();
            ValidateSimulationBuffers();
            ValidateCiArtifactCopy();
            ValidateObserverContactsAndMarkers();
            Debug.Log("PICO_REGRESSION_CHECKS_SUCCESS");
        }

        public static void ValidateHandInputEdges()
        {
            var type = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            object hand = Activator.CreateInstance(type);
            var sample = type.GetMethod("SampleValues");
            void Sample(bool grip, bool click, bool valid = true) => sample.Invoke(hand,
                new object[] { false, false, false, grip, click, Vector2.zero, valid });
            bool Flag(string name) => (bool)Field(hand, name);
            Sample(false, false);
            Require(Flag("Ready"), "Neutral valid input did not arm the hand.");
            Sample(false, true);
            Require(Flag("StickPressed"), "Stick down did not emit an edge.");
            Sample(false, true);
            Require(!Flag("StickPressed"), "Held stick repeated the click edge.");
            Sample(false, false); Sample(false, true);
            Require(Flag("StickPressed"), "A fresh stick click did not rearm.");
            Sample(true, false);
            Require(Flag("GripPressed") && Flag("Grip"), "Grip down did not arm a throw.");
            Sample(false, false, false);
            Require(!Flag("GripSampleValid") && !Flag("Grip") && !Flag("GripReleased") && Flag("Ready"),
                "Missing grip sample fabricated a release or invalidated the whole hand.");
            Sample(true, false);
            Require(Flag("Ready") && !Flag("Grip") && !Flag("GripPressed") && !Flag("GripReleased"),
                "Still-held grip rearmed after a missing sample.");
            Sample(false, false);
            Require(Flag("Ready") && !Flag("GripReleased"), "Old throw survived missing input until release.");
            Sample(true, false); Sample(false, false);
            Require(Flag("GripReleased"), "A new valid hold/release could not throw.");
            type.GetMethod("Invalidate").Invoke(hand, null);
            Sample(true, false);
            Require(!Flag("Ready") && !Flag("GripReleased"), "Disconnect/reconnect replayed an old release.");
            type.GetMethod("Invalidate").Invoke(hand, null);
            sample.Invoke(hand, new object[] { false, false, false, false, false, Vector2.zero, true });
            sample.Invoke(hand, new object[] { false, true, false, false, false, Vector2.zero, true });
            sample.Invoke(hand, new object[] { false, true, false, false, false, Vector2.zero, false });
            Require(Flag("Ready") && Flag("Secondary") && !Flag("SecondarySampleLost") && !Flag("SecondaryPressed"),
                "Missing grip sample dropped or invalidated a held B/Y button.");
            sample.Invoke(hand, new object[] { false, true, false, false, false, Vector2.zero, true });
            Require(Flag("Ready") && Flag("Secondary") && !Flag("SecondarySampleLost") && !Flag("SecondaryPressed"),
                "Restored grip sample fabricated a duplicate B/Y press.");

            // Round 20: Right-grip ADS edge & sample-loss isolation.
            type.GetMethod("Invalidate").Invoke(hand, null);
            Sample(false, false, true);
            Require(Flag("Ready") && !Flag("GripPressed"), "Neutral sample should not emit GripPressed.");
            Sample(true, false, true);
            Require(Flag("GripPressed") && Flag("Grip"), "Valid right-grip press did not emit GripPressed.");
            Sample(true, false, false);
            Require(Flag("Ready") && !Flag("GripSampleValid") && !Flag("GripPressed") && !Flag("GripReleased"),
                "Grip sample loss fabricated ADS press/release or invalidated hand.");
            Sample(true, false, true);
            Require(Flag("Ready") && !Flag("GripPressed"), "Recovering grip while held fabricated GripPressed.");
            Sample(false, false, true); Sample(true, false, true);
            Require(Flag("GripPressed"), "Fresh grip press after neutral sample did not re-arm ADS.");
            Debug.Log("PICO_HAND_INPUT_EDGES_SUCCESS");
        }

        public static void CheckSampledInputDispatch(VRPlayerController player)
        {
            var type = typeof(VRPlayerController).GetNestedType("HandInput", BindingFlags.NonPublic);
            object hand = Activator.CreateInstance(type);
            var sample = type.GetMethod("SampleValues");
            var field = typeof(VRPlayerController).GetField("_rightInput", BindingFlags.Instance | BindingFlags.NonPublic);
            var dispatch = typeof(VRPlayerController).GetMethod("DispatchStickClick", BindingFlags.Instance | BindingFlags.NonPublic);
            void Sample(bool click)
            {
                sample.Invoke(hand, new object[] { false, false, false, false, click, Vector2.zero, true });
                field.SetValue(player, hand);
                dispatch.Invoke(player, null);
                hand = field.GetValue(player); // Native dispatch may invalidate controls; sample the actual resulting state.
            }
            bool camera = player.LegacyCameraEnabled;
            bool reticle = player.ReticleVisible;
            Require(player.Sim.Phase == GamePhase.Ready, "Dispatch fixture must start in the menu.");
            Sample(false); Sample(true);
            Require(player.LegacyCameraEnabled != camera, "Sampled menu click did not toggle the camera option.");
            Sample(true);
            Require(player.LegacyCameraEnabled != camera, "Held menu click toggled twice.");
            Sample(false); Sample(true);
            Require(player.LegacyCameraEnabled == camera, "Second menu click did not restore the option.");
            player.StartNewCampaign();
            Require(player.Sim.Phase == GamePhase.Playing && !player.SafetyPaused, "Native mission entry did not arm the sampled battle fixture.");
            Sample(false); Sample(true);
            Require(player.ReticleVisible != reticle, "Sampled battle click did not toggle the reticle.");
            Sample(true);
            Require(player.ReticleVisible != reticle, "Held battle click toggled twice.");
            Sample(false); Sample(true);
            Require(player.ReticleVisible == reticle, "Second battle click did not restore the reticle.");
            player.QuitGame();
            Debug.Log("PICO_SAMPLED_DISPATCH_SUCCESS");
        }

        public static void ValidateSimulationBuffers()
        {
            var simulation = new GameSimulation();
            simulation.StartGame();
            var buffer = new System.Collections.Generic.List<SimEvent>(24) { new SimEvent { Kind = "stale" } };
            Require(ReferenceEquals(buffer, simulation.Step(float.NaN, buffer)) && buffer.Count == 0,
                "Reusable frame events were not cleared on invalid input.");
            for (int i = 0; i < 100; i++)
                Require(ReferenceEquals(buffer, simulation.Step(.05f, buffer)), "Simulation allocated a replacement frame list.");
            var first = simulation.Step(.05f);
            string[] saved = first.Select(item => item.Kind).ToArray();
            var second = simulation.Step(.05f);
            Require(!ReferenceEquals(first, second) && saved.SequenceEqual(first.Select(item => item.Kind)),
                "Compatibility Step mutated an earlier caller-owned result.");
            Debug.Log("PICO_SIMULATION_BUFFERS_SUCCESS");
        }

        public static void ValidateObserverContactsAndMarkers()
        {
            const int layer = 30;
            var rig = new GameObject("QA isolated observer rig");
            rig.SetActive(false);
            var player = rig.AddComponent<VRPlayerController>();
            var eye = new GameObject("QA observer eye");
            eye.transform.SetParent(rig.transform);
            Vector3 origin = new Vector3(1000f, 100f, 1000f);
            eye.transform.position = origin;
            player.HeadCamera = eye.transform;
            player.ObstacleMask = 1 << layer;
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.layer = layer;
            target.transform.position = origin + Vector3.forward * 2f;
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.layer = layer;
            blocker.transform.position = origin + Vector3.forward * 1.49f;
            blocker.transform.localScale = new Vector3(.8f, .8f, .005f);
            // EditMode exercises the real hit-point/visibility logic without creating runtime-only effects.
            // PlayMode additionally checks the actual pooled renderers.
            var effects = Application.isPlaying ? new ShanghaiCombatEffects() :
                (ShanghaiCombatEffects)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ShanghaiCombatEffects));
            typeof(VRPlayerController).GetField("_effects", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, effects);
            try
            {
                Physics.SyncTransforms();
                var collider = target.GetComponent<Collider>();
                Require(collider.Raycast(new Ray(origin, Vector3.forward), out var hit, 3f), "No target contact in observer fixture.");
                var shotType = typeof(VRPlayerController).GetNestedType("ShotSolution", BindingFlags.NonPublic);
                object Shot(RaycastHit contact)
                {
                    object shot = Activator.CreateInstance(shotType);
                    shotType.GetField("Point").SetValue(shot, contact.point);
                    shotType.GetField("Normal").SetValue(shot, contact.normal);
                    shotType.GetField("Hit").SetValue(shot, contact);
                    shotType.GetField("HasHit").SetValue(shot, true);
                    return shot;
                }
                var observer = typeof(VRPlayerController).GetMethod("ObserverBlocksAim", BindingFlags.Instance | BindingFlags.NonPublic);
                Require((bool)observer.Invoke(player, new[] { Shot(hit) }), "Independent thin board within 2.5cm was incorrectly exempted.");
                blocker.SetActive(false);
                Physics.SyncTransforms();
                Require(!(bool)observer.Invoke(player, new[] { Shot(hit) }), "A target's own contact was incorrectly hidden.");
                var sideRay = new Ray(origin + new Vector3(1f, 0f, 1.51f), Vector3.left);
                Require(collider.Raycast(sideRay, out var side, 2f), "No side contact in near-corner fixture.");
                Require((bool)observer.Invoke(player, new[] { Shot(side) }), "Another face within 2.5cm of a same-box edge was exempted.");

                var visibility = typeof(VRPlayerController).GetMethod("HitMarkerVisible", BindingFlags.Instance | BindingFlags.NonPublic);
                var marker = (MeshRenderer)typeof(ShanghaiCombatEffects).GetField("_hitMarker", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(effects);
                Vector3 other = origin + new Vector3(2f, 0f, 1.5f);
                effects.ConfirmHit(hit.point, hit.normal);
                blocker.SetActive(true);
                Physics.SyncTransforms();
                bool hitVisible = (bool)visibility.Invoke(player, null);
                Require(!hitVisible, "Hidden target A inherited clear target B's visibility.");
                if (Application.isPlaying)
                {
                    effects.Aim(other, Vector3.back, origin, false, true, new Vector3[0], 0, 1f, hitVisible);
                    Require(!marker.gameObject.activeSelf, "Hidden target A renderer inherited clear B visibility.");
                }
                blocker.transform.position = origin + new Vector3(1f, 0f, .75f);
                blocker.transform.localScale = Vector3.one * .3f;
                Physics.SyncTransforms();
                hitVisible = (bool)visibility.Invoke(player, null);
                Require(hitVisible, "Visible target A inherited hidden target B's visibility.");
                if (Application.isPlaying)
                {
                    effects.Aim(other, Vector3.back, origin, false, false, new Vector3[0], 0, 1f, hitVisible);
                    Require(marker.gameObject.activeSelf && Vector3.Distance(marker.transform.position, hit.point) < .04f,
                        "Visible target A renderer inherited hidden B visibility or moved to B.");
                    effects.Aim(other, Vector3.back, origin, false, false, new Vector3[0], 0);
                    Require(!marker.gameObject.activeSelf, "Global hide/pause left a hit marker visible.");
                    Debug.Log("PICO_INDEPENDENT_MARKER_RENDERERS_SUCCESS");
                }
                Debug.Log("PICO_OBSERVER_CONTACTS_AND_MARKERS_SUCCESS");
            }
            finally
            {
                typeof(VRPlayerController).GetField("_effects", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, null);
                if (Application.isPlaying) effects.Dispose();
                UnityEngine.Object.DestroyImmediate(blocker);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(rig);
            }
        }

        public static void ValidateCiArtifactCopy()
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "shanghai-ci-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(directory);
            try
            {
                string source = System.IO.Path.Combine(directory, "source.apk");
                string destination = System.IO.Path.Combine(directory, "Android", "result.apk");
                byte[] bytes = { 1, 2, 3, 4 };
                System.IO.File.WriteAllBytes(source, bytes);
                ShanghaiVRBuilderMenu.CopyCiArtifact(source, destination);
                Require(System.IO.File.ReadAllBytes(destination).SequenceEqual(bytes), "GameCI custom output does not match the built APK.");
                ShanghaiVRBuilderMenu.CopyCiArtifact(source, source);
                bool rejected = false;
                try { ShanghaiVRBuilderMenu.CopyCiArtifact(source + ".missing", destination); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "GameCI publication accepted a missing APK.");
                Debug.Log("PICO_CI_ARTIFACT_COPY_SUCCESS");
            }
            finally { System.IO.Directory.Delete(directory, true); }
        }

        public static void ValidatePicoInputBindings()
        {
            var feature = ScriptableObject.CreateInstance<Pico4UltraInteractionProfile>();
            try
            {
                feature.enabled = true;
                var mapType = typeof(OpenXRInteractionFeature).GetNestedType("ActionMapConfig",
                    BindingFlags.Public | BindingFlags.NonPublic);
                var maps = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(mapType));
                typeof(OpenXRInteractionFeature).GetMethod("CreateActionMaps", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(feature, new object[] { maps });
                Require(maps.Count == 2 && maps.Cast<object>().Select(map => (string)Field(map, "desiredInteractionProfile"))
                    .OrderBy(value => value).SequenceEqual(new[] { "/interaction_profiles/bytedance/pico4_controller",
                        "/interaction_profiles/bytedance/pico4s_controller" }), "Expected both PICO controller profiles.");
                foreach (object map in maps)
                {
                    string profile = (string)Field(map, "desiredInteractionProfile");
                    Require(((IEnumerable)Field(map, "deviceInfos")).Cast<object>().Select(device => (string)Field(device, "userPath"))
                        .OrderBy(value => value).SequenceEqual(new[] { "/user/hand/left", "/user/hand/right" }),
                        "PICO action map does not cover both hands: " + profile);
                    var clicks = ((IEnumerable)Field(map, "actions")).Cast<object>().Where(action =>
                        ((IEnumerable)Field(action, "usages")).Cast<string>().Contains("Primary2DAxisClick")).ToArray();
                    Require(clicks.Length == 1, "Missing/duplicate thumbstick click usage: " + profile);
                    Require(Field(clicks[0], "type").ToString() == "Binary", "Thumbstick click must be binary: " + profile);
                    Require(((IEnumerable)Field(clicks[0], "bindings")).Cast<object>().Any(binding =>
                        (string)Field(binding, "interactionPath") == "/input/thumbstick/click" &&
                        (string)Field(binding, "interactionProfileName") == profile), "Missing thumbstick click path: " + profile);
                }
                Debug.Log("PICO_INPUT_BINDINGS_SUCCESS");
            }
            finally { UnityEngine.Object.DestroyImmediate(feature); }
        }

        private static object Field(object value, string name) => value.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(value);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
#endif
