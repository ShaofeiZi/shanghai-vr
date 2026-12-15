#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Input;
using Object = UnityEngine.Object;
using Pose = UnityEngine.Pose;

namespace ShanghaiVR.EditorTools
{
    public static partial class ShanghaiVRReleaseChecks
    {
        public static void ValidateScene()
        {
            try
            {
                Require(!EditorApplication.isPlaying, "Scene validation must run in EditMode.");
                ShanghaiVRRegressionChecks.ValidatePicoInputBindings();
                if (SceneManager.GetActiveScene().path != ScenePath)
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == ScenePath), "Main scene is not enabled in build settings.");
                var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
                Require(xr != null && xr.InitManagerOnStart && xr.Manager != null &&
                    xr.Manager.automaticLoading && xr.Manager.automaticRunning &&
                    xr.Manager.activeLoaders.Any(l => l is OpenXRLoader), "Android OpenXR automatic loader is missing.");
                var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
                Require(settings != null && settings.GetFeature<Pico4UltraInteractionProfile>()?.enabled == true &&
                    settings.GetFeature<OculusTouchControllerProfile>()?.enabled == true, "Android controller interaction profiles are disabled.");
                var mapType = typeof(OpenXRInteractionFeature).GetNestedType("ActionMapConfig", BindingFlags.Public | BindingFlags.NonPublic);
                var createMaps = typeof(OpenXRInteractionFeature).GetMethod("CreateActionMaps", BindingFlags.Instance | BindingFlags.NonPublic);
                var localizedName = mapType?.GetField("localizedName");
                var normalizeName = typeof(OpenXRInput).GetMethod("SanitizeStringForOpenXRPath", BindingFlags.Static | BindingFlags.NonPublic);
                Require(mapType != null && createMaps != null && localizedName != null && normalizeName != null, "Cannot inspect OpenXR action maps.");
                var actionMaps = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(mapType));
                foreach (var feature in settings.GetFeatures<OpenXRInteractionFeature>().Where(f => f.enabled))
                    createMaps.Invoke(feature, new object[] { actionMaps });
                Require(actionMaps.Count > 0 && actionMaps.Cast<object>().GroupBy(m =>
                    (string)normalizeName.Invoke(null, new[] { localizedName.GetValue(m) }), StringComparer.Ordinal).All(g => g.Count() == 1),
                    "OpenXR ActionSet localized names must be unique.");
                Require(PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64 &&
                    PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) == ScriptingImplementation.IL2CPP &&
                    !PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android) &&
                    PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).SequenceEqual(new[] { GraphicsDeviceType.Vulkan }),
                    "Expected ARM64-only, IL2CPP and explicit Vulkan.");
                Require(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset, "Active pipeline is not URP.");
                var urpSerialized = new SerializedObject(GraphicsSettings.currentRenderPipeline);
                var textureReferences = urpSerialized.FindProperty("m_Textures");
                Require(textureReferences != null &&
                    textureReferences.FindPropertyRelative("blueNoise64LTex")?.objectReferenceValue != null &&
                    textureReferences.FindPropertyRelative("bayerMatrixTex")?.objectReferenceValue != null,
                    "URP runtime texture references are missing; Android cannot use the Editor-only resource reload.");
                var rendererList = urpSerialized.FindProperty("m_RendererDataList");
                var activeRenderer = rendererList != null && rendererList.arraySize > 0
                    ? rendererList.GetArrayElementAtIndex(0).objectReferenceValue as UniversalRendererData : null;
                Require(activeRenderer != null && activeRenderer.postProcessData != null,
                    "URP UniversalRendererData must reference PostProcessData for filmic color grading.");
                var volumes = Object.FindObjectsOfType<Volume>(true);
                Require(volumes.Any(v => v.isGlobal && v.sharedProfile != null && v.sharedProfile.Has<Tonemapping>()),
                    "Global filmic Tonemapping Volume is missing.");
                var atmoShader = Resources.Load<Shader>("ShanghaiVR/WarAtmosphereUnlit");
                Require(atmoShader != null && !ShaderUtil.ShaderHasError(atmoShader),
                    "WarAtmosphereUnlit shader is missing or has compile errors.");
                var players = Object.FindObjectsOfType<VRPlayerController>(true);
                Require(players.Length == 1, "Expected exactly one player.");
                var p = players[0];
                Require(p.XROrigin && p.HeadCamera && p.LeftController && p.RightController &&
                    p.SmgModel && p.FoldingCameraModel && p.PlayerMuzzlePoint && p.SoldierPrefab && p.OfficerPrefab, "Player references are incomplete.");
                Require(p.HeadCamera.IsChildOf(p.XROrigin) && p.LeftController.IsChildOf(p.XROrigin) &&
                    p.RightController.IsChildOf(p.XROrigin) && p.PlayerMuzzlePoint.IsChildOf(p.SmgModel.transform), "Rig/model reference hierarchy is invalid.");
                var camera = p.HeadCamera.GetComponent<Camera>();
                Require(camera && camera.CompareTag("MainCamera") && camera.nearClipPlane >= 0.01f &&
                    camera.nearClipPlane <= 0.1f && camera.farClipPlane >= 90f && camera.farClipPlane <= 250f, "Camera/tag/near/far is unsuitable for VR.");
                var poses = Object.FindObjectsOfType<TrackedPoseDriver>(true);
                Require(poses.Length == 3, "Expected three tracked poses.");
                var targets = new[] { p.HeadCamera, p.LeftController, p.RightController };
                var sources = new[] { TrackedPoseDriver.TrackedPose.Center, TrackedPoseDriver.TrackedPose.LeftPose, TrackedPoseDriver.TrackedPose.RightPose };
                for (int i = 0; i < targets.Length; i++)
                    Require(poses.Any(d => d.transform == targets[i] && d.poseSource == sources[i] &&
                        d.trackingType == TrackedPoseDriver.TrackingType.RotationAndPosition), "Head/hand Position+Rotation pose is missing.");
                var hud = p.GetComponent<ShanghaiVRHud>();
                Require(hud, "HUD component is missing.");
                var font = Resources.Load<Font>("ShanghaiVR/ChineseUI");
                Require(font && File.Exists(AssetDatabase.GetAssetPath(font)) &&
                    AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GetAssetPath(font)) == font, "Bundled offline HUD font cannot load.");
                foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects()) CheckTree(root);
                var models = Directory.GetFiles("Assets/ShanghaiVR/Models", "*.glb", SearchOption.AllDirectories);
                Require(models.Length == 23, "Expected all 23 GLB assets.");
                foreach (var path in models)
                {
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\', '/'));
                    Require(model && model.GetComponentsInChildren<Renderer>(true).Length > 0, "GLB cannot load/render: " + path);
                    CheckTree(model);
                }
                CheckTree(p.SoldierPrefab); CheckTree(p.OfficerPrefab);
                CheckTree(p.MachineGunnerPrefab); CheckTree(p.RoninPrefab);
                CheckTree(p.BossSamuraiPrefab); CheckTree(p.NinjaPrefab);
                CheckTree(p.BioSoldierPrefab); CheckTree(p.CivilianPrefab);
                var world = GameObject.Find("ShanghaiWorld");
                Require(world && world.GetComponent<ShanghaiCampaignWorld>(), "Campaign world controller is missing.");
                var campaignWorld = world.GetComponent<ShanghaiCampaignWorld>();
                Require(LightmapSettings.lightmaps.Length == 0, "Baked lightmaps are forbidden in the mobile campaign.");
                Require(!world.GetComponentsInChildren<ParticleSystemRenderer>(true).Any(),
                    "Campaign atmosphere must use pooled MeshRenderers, not ParticleSystemRenderer.");
                var staticCampaignMeshes = world.GetComponentsInChildren<MeshFilter>(true)
                    .Select(filter => filter.sharedMesh).Where(mesh => mesh &&
                        AssetDatabase.GetAssetPath(mesh).StartsWith("Assets/ShanghaiVR/Settings/Meshes/", StringComparison.Ordinal))
                    .Distinct().ToArray();
                Require(staticCampaignMeshes.Length > 0 && staticCampaignMeshes.All(mesh => !mesh.isReadable),
                    "Static campaign meshes retain unnecessary runtime-readable CPU copies.");
                foreach (var pair in new[] {
                    new { Wall = "GreyBrick", Prefix = "shanghai-grey-brick" },
                    new { Wall = "RedBrick", Prefix = "shanghai-red-brick" },
                    new { Wall = "AgedPlaster", Prefix = "aged-plaster" },
                    new { Wall = "StoneTrim", Prefix = "stone-trim" } })
                {
                    var damp = AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/ShanghaiVR/Settings/Materials/Campaign_MasonryRisingDamp_" + pair.Wall + ".mat");
                    var source = AssetDatabase.LoadAssetAtPath<Texture2D>(
                        "Assets/ShanghaiVR/Textures/environment/" + pair.Prefix + "_basecolor.png");
                    Require(damp && source && damp.GetTexture("baseColorTexture") == source,
                        "Rising-damp material cache reused the wrong wall source: " + pair.Wall);
                }
                Require(GameSimulation.Stages.Length == 16, "Four chapters and sixteen missions are required.");
                var emptySectors = new List<string>();
                try
                {
                    for (int index = 0; index < GameSimulation.Stages.Length; index++)
                    {
                        var stage = GameSimulation.Stages[index];
                        campaignWorld.ActivateStage(index);
                        var stageRoot = world.transform.Find("CampaignStage_" + index.ToString("00"));
                        Require(stageRoot && stageRoot.gameObject.activeInHierarchy, "Campaign root missing/inactive: " + stage.Name);
                        Require(world.transform.Cast<Transform>().Count(t => t.name.StartsWith("CampaignStage_") && t.gameObject.activeSelf) == 1,
                            "Multiple campaign stages remain active: " + stage.Name);
                        for (int beat = 0; beat < CampaignRoute.Count; beat++)
                        {
                        campaignWorld.ActivateRoute(index, beat);
                        var room = stageRoot.Find("Route_" + beat);
                        string site = stage.Name + "/" + CampaignRoute.Get(index, beat).Place;
                        Require(room && room.gameObject.activeInHierarchy &&
                            stageRoot.Cast<Transform>().Count(t => t.name.StartsWith("Route_") && t.gameObject.activeSelf) == 1,
                            "Expected exactly one authored location: " + site);
                        if (index == 15 && beat == 3)
                        {
                            var chamber = room.Find("FinalDuelChamber");
                            Require(chamber, "Final duel chamber is missing.");
                            bool active = chamber.gameObject.activeSelf;
                            var independentCoverVisuals = campaignWorld.DuelCoverObjects == null ? new GameObject[0] :
                                campaignWorld.DuelCoverObjects.Where(go => go && go.name.Contains("Visual")).ToArray();
                            Require(independentCoverVisuals.Length >= 4 && independentCoverVisuals.All(go =>
                                go.GetComponentsInChildren<Renderer>(true).Length > 0),
                                "Final cover visuals must remain independent of the static route batch.");
                            campaignWorld.SetDuelRoomActive(true);
                            try
                            {
                                CheckStationArtBudget(room, site + "/duel");
                                Physics.SyncTransforms();
                                foreach (float x in new[] { -6f, -5.68f, 0f, 5.68f, 6f })
                                    Require(Physics.Raycast(room.position + new Vector3(x, .5f, 0f), Vector3.down, out var floor, 1f) &&
                                        floor.collider.name == "TatamiFloor" && Mathf.Abs(floor.point.y - room.position.y - .005f) < .001f,
                                        "Outdoor floor intrudes into the final chamber at x=" + x);
                                Require(!room.GetComponentsInChildren<Transform>(false).Any(t =>
                                    t.name == "PlayerCoverVisual" || t.name.StartsWith("EnemyBarricadeVisual_", StringComparison.Ordinal)),
                                    "Outdoor cover visuals must be removed from the final tatami chamber.");
                                Require(!room.GetComponentsInChildren<Collider>(false).Any(c =>
                                    c.name == "PlayerCover" || c.name.StartsWith("EnemyCover_", StringComparison.Ordinal)),
                                    "Outdoor cover colliders must be disabled inside the final tatami chamber.");
                            }
                            finally { campaignWorld.SetDuelRoomActive(active); }
                            Require(!room.GetComponentsInChildren<Transform>(true).Any(t =>
                                t.name == "Irregular granite setts" || t.name == "RecessedCobbleMortar" ||
                                t.name == "Sidewalk" || t.name == "Curb"),
                                "Outdoor road overlay must not cover the final tatami chamber.");
                        }
                        CheckStationArtBudget(room, site);
                        Require(room.GetComponentsInChildren<Collider>().Count(c => c.enabled && !c.isTrigger && !c.attachedRigidbody) >= 8,
                            "Static environment collision incomplete: " + site);
                        var geometry = stageRoot.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.bounds.size.y > 0.5f).ToArray();
                        Physics.SyncTransforms();
                        float z = CampaignRoute.Z(index, beat);
                        var eye = new Vector3(0, 1.6f, z);
                        Require(Physics.Raycast(eye, Vector3.down, out var ground, 3f) && ground.collider.transform.IsChildOf(room),
                            "No physical floor at " + site);
                        Require(Physics.Raycast(new Vector3(0, 0.55f, z), Vector3.back, out var cover, 2f) &&
                            cover.collider.transform.IsChildOf(room) && !cover.collider.isTrigger, "No crouch cover at " + site);
                        foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                            if (!geometry.Any(r => { var v = r.bounds.center - eye; v.y = 0;
                                return r.bounds.IntersectRay(new Ray(eye, direction), out float distance) &&
                                    distance < camera.farClipPlane || v.magnitude > 3 && v.magnitude < camera.farClipPlane &&
                                    Vector3.Dot(v.normalized, direction) > 0.7f; }))
                                emptySectors.Add(site + ": " + direction);
                        foreach (var point in GameSimulation.GetCoverPositions(index, beat))
                            Require(Physics.Raycast(point + new Vector3(0, 0.4f, 0), Vector3.forward, out var enemyCover, 1.2f) &&
                                enemyCover.collider.transform.IsChildOf(room), "Missing AI cover at " + site + ": " + point);
                        }
                    }
                }
                finally { campaignWorld.ActivateStage(0); }
                Require(emptySectors.Count == 0, "Empty 360-degree sectors: " + string.Join("; ", emptySectors));
                Note("PASS 场景结构：Android OpenXR、三路6DoF、15 GLB、离线字体；逐一激活四章十六关的64处独立地点，检查地面、掩体与360环境。");
                Debug.Log("PICO_SCENE_CHECKS_SUCCESS");
            }
            catch (Exception e) { Note("FAIL 场景结构：" + e); throw; }
        }

        private static void CheckStationArtBudget(Transform room, string site)
        {
            var localLights = room.GetComponentsInChildren<Light>(false)
                .Where(light => light.type != LightType.Directional).ToArray();
            Require(localLights.Length <= 2, "Additional-light budget exceeded at " + site);
            Require(localLights.All(light => light.shadows == LightShadows.None),
                "Additional-light shadows are forbidden at " + site);
            var slice = room.Find("CampaignAAASlice");
            if (slice != null)
            {
                Require(slice.GetComponentsInChildren<Collider>(true).Length == 0,
                    "The additive campaign art layer must remain visual-only at " + site);
                foreach (var atmo in slice.GetComponentsInChildren<ShanghaiBattleAtmosphere>(false))
                {
                    Require(atmo.Embers == null || atmo.Embers.Length <= 24, "Mote budget exceeded at " + site);
                    Require(atmo.SmokePlumes == null || atmo.SmokePlumes.Length <= 6, "Smoke budget exceeded at " + site);
                }
            }
            int shafts = room.GetComponentsInChildren<Transform>(false).Count(t =>
                t.name.IndexOf("shaft", StringComparison.OrdinalIgnoreCase) >= 0 && t.GetComponent<MeshRenderer>());
            Require(shafts <= 3, "Fake volumetric beam budget exceeded at " + site);
        }

        private static void CheckTree(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0, "Missing script: " + root.name + "/" + t.name);
                foreach (var component in t.GetComponents<Component>().Where(c => c != null))
                {
                    var property = new SerializedObject(component).GetIterator();
                    while (property.Next(true))
                        if (property.propertyType == SerializedPropertyType.ObjectReference)
                            Require(property.objectReferenceValue != null || property.objectReferenceInstanceIDValue == 0, "Broken reference: " + t.name + "." + property.propertyPath);
                }
            }
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                Require(mesh && mesh.vertexCount > 0 && renderer.sharedMaterials.Length > 0, "Missing/empty mesh/materials: " + renderer.name);
                foreach (var material in renderer.sharedMaterials)
                {
                    Require(material && material.shader && material.shader.name != "Hidden/InternalErrorShader", "Missing/error shader: " + renderer.name);
                    if (ShaderUtil.ShaderHasError(material.shader))
                    {
                        var msgs = ShaderUtil.GetShaderMessages(material.shader);
                        string detail = msgs != null && msgs.Length > 0
                            ? " | " + string.Join(" ; ", msgs.Select(m => $"L{m.line}: {m.message} ({m.messageDetails})"))
                            : "";
                        throw new InvalidOperationException("Shader compile error: " + material.shader.name + detail);
                    }
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                        Require(material.shader.isSupported, "Unsupported desktop shader: " + material.shader.name);
                }
            }
        }
    }
}
#endif
