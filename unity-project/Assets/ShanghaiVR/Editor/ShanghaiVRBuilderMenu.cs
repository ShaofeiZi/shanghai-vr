#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SpatialTracking;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace ShanghaiVR.EditorTools
{
    /// <summary>
    /// One-click Unity Editor setup & APK build menu for PICO 4 Ultra (OpenXR + Vulkan + ARM64).
    /// </summary>
    public static partial class ShanghaiVRBuilderMenu
    {
        private const string ModelsFolder = "Assets/ShanghaiVR/Models";
        private const string SettingsFolder = "Assets/ShanghaiVR/Settings";
        private const string ScenePath = "Assets/ShanghaiVR/Scenes/ShanghaiMain.unity";
        private const string SkyPath = "Assets/ShanghaiVR/Lighting/overcast-street.hdr";
        private const string NightSkyPath = "Assets/ShanghaiVR/Lighting/war-night-raid.hdr";
        private const string BattleDaySkyPath = "Assets/ShanghaiVR/Lighting/bf1-daylight-clouds.hdr";
        private const string OvercastSkyPath = "Assets/ShanghaiVR/Lighting/bf1-overcast-rain.hdr";
        private const string SunsetSkyPath = "Assets/ShanghaiVR/Lighting/bf1-industrial-sunset.hdr";
        private const string PostProcessDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
        private static readonly Dictionary<Material, Material> SharedMaterials = new Dictionary<Material, Material>();
        private static readonly Dictionary<string, Material> WorldMaterials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> WorldMeshes = new Dictionary<string, Mesh>();
        private static List<MeshFilter> StageDetails;
        private static readonly Dictionary<string, string> MaterialTextures = new Dictionary<string, string>
        {
            { "GreyBrick", "environment/shanghai-grey-brick" },
            { "RedBrick", "environment/shanghai-red-brick" },
            { "AgedPlaster", "environment/aged-plaster" },
            { "StoneTrim", "environment/stone-trim" },
            { "RoofTile", "environment/roof-tile" },
            { "WoodShutter", "environment/wood-shutter" },
            { "WroughtIron", "props/cast-iron" },
            { "WetCobbleRoad", "environment/wet-cobble" },
            { "SidewalkSlab", "environment/sidewalk-slab" },
            { "GraniteCurb", "environment/stone-trim" },
            { "TramSteelRail", "items/gun-steel" },
            { "AwningIron", "props/cast-iron" },
            { "CarPaint", "props/car-paint" },
            { "LanternWood", "environment/wood-shutter" },
            { "LanternGold", "items/aged-brass" },
            { "ShopSignAtlas", "props/shop-signs" },
            { "SignFrameWood", "environment/wood-shutter" },
            { "SignBracketIron", "props/cast-iron" },
            { "ClutterWood", "props/crate-wood" },
            { "ClutterIron", "props/cast-iron" },
            { "BurlapSack", "environment/burlap" },
            { "LampCastIron", "props/cast-iron" },
            { "UtilityIron", "props/cast-iron" },
            { "ChimneyBrick", "environment/shanghai-red-brick" },
            { "PoleWood", "environment/wood-shutter" },
            { "CrateWood", "props/crate-wood" },
            { "CrateIron", "props/cast-iron" },
            { "CameraLeather", "items/camera-leather" },
            { "AgedBrass", "items/aged-brass" },
            { "GunSteel", "items/gun-steel" },
            { "WalnutWood", "items/walnut-wood" },
            { "LeatherGear", "characters/leather-boots" },
            { "HelmetMetal", "characters/helmet-metal" },
            { "UniformBrass", "items/aged-brass" },
            { "EnemyGunSteel", "items/gun-steel" },
            { "EnemyGunWood", "items/walnut-wood" },
            { "CoatCuff", "characters/officer-uniform" },
            { "FaceSkin", "characters/battle-skin" },
            { "PlayerSkin", "characters/battle-skin" },
            { "CombatGlove", "characters/combat-glove" },
            { "WristBandage", "characters/wrist-bandage" },
        };

        [MenuItem("Shanghai VR/1. 配置 PICO 4 Ultra (Android + Vulkan + Linear)")]
        public static void ConfigurePicoBuildSettings()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Could not switch to Android.");
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.companyName = "ShanghaiVR";
            PlayerSettings.productName = "血战上海滩VR";
            PlayerSettings.bundleVersion = "1.4.17";
            PlayerSettings.Android.bundleVersionCode = 23;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.shanghaivr.pico");
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.useAPKExpansionFiles = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            var playerSettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            playerSettings.FindProperty("activeInputHandler").intValue = 1;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();

            if (!Application.isBatchMode) EditorUtility.DisplayDialog(
                "PICO 4 Ultra 基础配置完成",
                "已切换为 Android ARM64 + IL2CPP + Vulkan + Linear。\n\n请在 Project Settings -> XR Plug-in Management (Android) 中勾选 OpenXR，并在 OpenXR Features 中启用 PICO / Android Touch Controller 配置。",
                "好的"
            );
        }

        [MenuItem("Shanghai VR/1b. 配置 Android OpenXR 和移动 URP")]
        public static void ConfigureOpenXR()
        {
            const string folder = "Assets/XR/Settings";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget settings))
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, folder + "/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            }
            if (!settings.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                settings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = settings.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            general.Manager.automaticLoading = true;
            general.Manager.automaticRunning = true;
            if (!XRPackageMetadataStore.AssignLoader(general.Manager,
                    typeof(OpenXRLoader).FullName, BuildTargetGroup.Android))
                throw new InvalidOperationException("Could not enable Android OpenXR Loader.");
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openxr == null) throw new InvalidOperationException("Android OpenXR settings are missing.");
            var pico = openxr.GetFeature<Pico4UltraInteractionProfile>();
            if (pico == null) throw new InvalidOperationException("PICO controller profile is missing.");
            pico.enabled = true;
            var touch = openxr.GetFeature<OculusTouchControllerProfile>();
            if (touch == null) throw new InvalidOperationException("Oculus Touch compatibility profile is missing.");
            touch.enabled = true;
            openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            EditorUtility.SetDirty(openxr);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.Manager);
            EditorUtility.SetDirty(settings);
            ConfigureRenderPipeline();
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureRenderPipeline()
        {
            const string folder = SettingsFolder;
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(folder + "/PicoRenderer.asset");
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, folder + "/PicoRenderer.asset");
            }
            renderer.renderingMode = RenderingMode.Forward;
            var postData = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostProcessDataPath);
            if (postData == null)
                throw new InvalidOperationException("URP PostProcessData asset not found at: " + PostProcessDataPath);
            renderer.postProcessData = postData;
            EditorUtility.SetDirty(renderer);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(folder + "/PicoURP.asset");
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, folder + "/PicoURP.asset");
            }
            // Reload missing resources in the Editor and serialize them for Android.
            var textures = pipeline.textures;
            if (textures.blueNoise64LTex == null || textures.bayerMatrixTex == null)
                throw new InvalidOperationException("Could not initialize URP runtime textures.");
            var serialized = new SerializedObject(pipeline);
            var list = serialized.FindProperty("m_RendererDataList");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            serialized.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            serialized.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            serialized.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
            serialized.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.Low;
            serialized.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.PerPixel;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 40;
            pipeline.shadowCascadeCount = 3;
            pipeline.shadowDepthBias = 0.5f;
            pipeline.shadowNormalBias = 0.3f;
            pipeline.maxAdditionalLightsCount = 2;
            pipeline.supportsHDR = false;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.useSRPBatcher = true;
            pipeline.supportsDynamicBatching = false;
            GraphicsSettings.renderPipelineAsset = pipeline;
            QualitySettings.renderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
            EnsureRuntimeShaderRetentionMaterials();
        }

        private static void EnsureRuntimeShaderRetentionMaterials()
        {
            const string folder = "Assets/ShanghaiVR/Resources/ShanghaiVR";
            Directory.CreateDirectory(folder);
            EnsureRuntimeShaderMaterial(folder + "/RuntimeUrpLit.mat", "Universal Render Pipeline/Lit");
            EnsureRuntimeShaderMaterial(folder + "/RuntimeUrpUnlit.mat", "Universal Render Pipeline/Unlit");
        }

        private static void EnsureRuntimeShaderMaterial(string assetPath, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException("Missing required URP shader for Android retention: " + shaderName);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing == null)
            {
                existing = new Material(shader);
                AssetDatabase.CreateAsset(existing, assetPath);
            }
            else if (existing.shader != shader)
            {
                existing.shader = shader;
                EditorUtility.SetDirty(existing);
            }
        }

        // GameCI forwards these environment variables from its documented Android signing inputs.
        // Never persist a CI key in the source tree or replace the developer's signing settings.
        public static void BuildAllBatchCI()
        {
            string key = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_BASE64");
            string password = Environment.GetEnvironmentVariable("ANDROID_KEYSTORE_PASS");
            string alias = Environment.GetEnvironmentVariable("ANDROID_KEYALIAS_NAME");
            string aliasPassword = Environment.GetEnvironmentVariable("ANDROID_KEYALIAS_PASS");
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(aliasPassword))
                throw new InvalidOperationException("CI requires all four Android signing secrets; refusing an incompatible random debug key.");
            string keyPath = Path.Combine(Path.GetTempPath(), "shanghai-vr-" + Guid.NewGuid().ToString("N") + ".keystore");
            bool originalCustom = PlayerSettings.Android.useCustomKeystore;
            string originalName = PlayerSettings.Android.keystoreName, originalPassword = PlayerSettings.Android.keystorePass;
            string originalAlias = PlayerSettings.Android.keyaliasName, originalAliasPassword = PlayerSettings.Android.keyaliasPass;
            try
            {
                File.WriteAllBytes(keyPath, Convert.FromBase64String(key));
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keyPath;
                PlayerSettings.Android.keystorePass = password;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = aliasPassword;
                BuildAllBatch();
                var arguments = Environment.GetCommandLineArgs();
                int outputIndex = Array.IndexOf(arguments, "-customBuildPath");
                if (outputIndex < 0 || outputIndex + 1 >= arguments.Length || string.IsNullOrEmpty(arguments[outputIndex + 1]))
                    throw new InvalidOperationException("GameCI must provide -customBuildPath for its output contract.");
                CopyCiArtifact(Path.GetFullPath(Path.Combine(Application.dataPath, "../../build-apk/shanghai-vr-pico4u.apk")),
                    arguments[outputIndex + 1]);
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = originalCustom;
                PlayerSettings.Android.keystoreName = originalName;
                PlayerSettings.Android.keystorePass = originalPassword;
                PlayerSettings.Android.keyaliasName = originalAlias;
                PlayerSettings.Android.keyaliasPass = originalAliasPassword;
                if (File.Exists(keyPath)) File.Delete(keyPath);
            }
        }

        internal static void CopyCiArtifact(string source, string destination)
        {
            source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
            if (!File.Exists(source) || new FileInfo(source).Length == 0)
                throw new InvalidOperationException("Cannot publish a missing/empty CI APK.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (!string.Equals(source, destination, StringComparison.Ordinal)) File.Copy(source, destination, true);
        }

        // Fast player rebuild after source-only fixes, for a scene already generated by BuildAllBatch.
        // CI still uses BuildAllBatchCI so its scene is always reconstructed from source.
        public static void RebuildPlayerBatch()
        {
            ConfigurePicoBuildSettings();
            ConfigureOpenXR();
            if (!File.Exists(ScenePath)) throw new InvalidOperationException("Generate the main scene before rebuilding the player.");
            BuildPicoApk();
        }

        public static void BuildAllBatch()
        {
            ConfigurePicoBuildSettings();
            ConfigureOpenXR();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var models = Directory.GetFiles(ModelsFolder, "*.glb", SearchOption.AllDirectories);
            if (models.Length != 23)
                throw new InvalidOperationException($"Expected all 23 GLB assets, found {models.Length}.");
            Array.Sort(models, StringComparer.Ordinal);
            foreach (var file in models)
            {
                var asset = file.Replace('\\', '/');
                var modelImporter = AssetImporter.GetAtPath(asset);
                if (modelImporter == null) throw new InvalidOperationException("Missing GLB importer: " + asset);
                var importer = new SerializedObject(modelImporter);
                var animationMethod = importer.FindProperty("importSettings.animationMethod");
                if (animationMethod != null)
                {
                    animationMethod.intValue = (int)GLTFast.AnimationMethod.Legacy;
                    importer.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.WriteImportSettingsIfDirty(asset);
                }
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                LoadModel(asset);
            }
            BuildMainScene();
            var drivers = UnityEngine.Object.FindObjectsOfType<TrackedPoseDriver>();
            if (drivers.Length != 3)
                throw new InvalidOperationException($"Expected camera and two controller pose drivers, found {drivers.Length}.");
            Debug.Log("PICO_BUILD_INPUTS: Android OpenXR configured; 15 GLB assets imported; camera and both hands tracked.");
            BuildPicoApk();
        }

        [MenuItem("Shanghai VR/2. 一键搭建 360° 老上海主场景")]
        public static void BuildMainScene()
        {
            ConfigureRenderPipeline();
            ConfigureTextureImports();
            SharedMaterials.Clear();
            WorldMaterials.Clear();
            WorldMeshes.Clear();
            AtmosphereMaterials.Clear();
            Directory.CreateDirectory(SettingsFolder + "/Materials");
            Directory.CreateDirectory(SettingsFolder + "/Prefabs");
            Directory.CreateDirectory(SettingsFolder + "/Meshes");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            SetCampaignMeshesReadable(true);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var worldRoot = new GameObject("ShanghaiWorld");

            // Keep sky/IBL available in a headless build without a GPU-dependent probe bake.
            ConfigureSky();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.43f, 0.48f, 0.51f);
            RenderSettings.fogDensity = 0.0115f;

            var sunGo = new GameObject("OvercastSunLight");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.93f, 0.96f, 0.98f);
            sun.intensity = 1.65f;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.05f;
            sun.shadowNormalBias = 0.3f;
            sunGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            RenderSettings.sun = sun;

            var campaign = BuildCampaignWorld(worldRoot, sun);

            // XR Origin & VR Player Controller
            var rigGo = new GameObject("XR Origin (PICO 4 Ultra)");
            rigGo.transform.position = new Vector3(0f, 0f, 6f);
            rigGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigGo.transform, false);
            var camera = camGo.AddComponent<Camera>();
            camera.stereoTargetEye = StereoTargetEyeMask.Both;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 140f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = false;
            var cameraData = camGo.AddComponent<UniversalAdditionalCameraData>();
            cameraData.allowXRRendering = true;
            cameraData.renderPostProcessing = true;
            cameraData.requiresDepthTexture = false;
            cameraData.requiresColorTexture = false;
            cameraData.antialiasing = AntialiasingMode.None;
            BuildFilmicPostVolume(worldRoot.transform);
            camGo.AddComponent<AudioListener>();
            AddTracking(camGo, TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Center);

            var rightHand = new GameObject("RightHand Controller");
            rightHand.transform.SetParent(rigGo.transform, false);
            var leftHand = new GameObject("LeftHand Controller");
            leftHand.transform.SetParent(rigGo.transform, false);
            AddTracking(rightHand, TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.RightPose);
            AddTracking(leftHand, TrackedPoseDriver.DeviceType.GenericXRController, TrackedPoseDriver.TrackedPose.LeftPose);

            var smgPrefab = LoadModel("Assets/ShanghaiVR/Models/items/smg.glb");
            var camPrefab = LoadModel("Assets/ShanghaiVR/Models/items/folding-camera.glb");
            var smgInst = Place(smgPrefab, rightHand.transform, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), false);
            var camInst = Place(camPrefab, rightHand.transform, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), false);
            var handPrefab = LoadModel("Assets/ShanghaiVR/Models/characters/player-hands.glb");
            PlaceNode(handPrefab, "RightHand_GunPose", smgInst.transform, Vector3.zero, 0f, false);
            PlaceNode(handPrefab, "RightHand_CameraPose", camInst.transform, Vector3.zero, 0f, false);
            var muzzle = RequireNode(smgInst, "MuzzlePoint");
            // GLB points are authored along -Z; the existing held-model 180 yaw makes
            // the offset point forward in the Unity controller's +Z aiming space.
            muzzle.localRotation = Quaternion.Euler(0f, 180f, 0f);
            RequireNode(camInst, "LensPoint").localRotation = Quaternion.Euler(0f, 180f, 0f);
            camInst.SetActive(false);

            var player = rigGo.AddComponent<VRPlayerController>();
            player.XROrigin = rigGo.transform;
            player.HeadCamera = camGo.transform;
            player.RightController = rightHand.transform;
            player.LeftController = leftHand.transform;
            player.SmgModel = smgInst;
            player.FoldingCameraModel = camInst;
            player.WeaponsKit = PrepareKitPrefab("items/weapons-kit.glb", "weapons-kit");
            player.VehiclesKit = PrepareKitPrefab("props/vehicles-kit.glb", "vehicles-kit");
            player.PlayerMuzzlePoint = muzzle;
            player.SoldierPrefab = PrepareEnemyPrefab("soldier");
            player.OfficerPrefab = PrepareEnemyPrefab("officer");
            player.MachineGunnerPrefab = PrepareEnemyPrefab("ija-mg");
            player.RoninPrefab = PrepareEnemyPrefab("ronin");
            player.BossSamuraiPrefab = PrepareEnemyPrefab("boss-samurai");
            player.NinjaPrefab = PrepareEnemyPrefab("ninja");
            player.BioSoldierPrefab = PrepareEnemyPrefab("bio-soldier");
            player.CivilianPrefab = PrepareEnemyPrefab("civilian");
            campaign.Player = player;
            campaign.ActivateStage(0);
            rigGo.AddComponent<ShanghaiVRHud>();
            Physics.SyncTransforms();

            Directory.CreateDirectory("Assets/ShanghaiVR/Scenes");
            SetCampaignMeshesReadable(false);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save generated scene: " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("场景生成完成", $"已保存主场景到 {ScenePath}，可直接点击「3. 导出 PICO 4 Ultra APK」。", "好的");
        }

        [MenuItem("Shanghai VR/3. 导出 PICO 4 Ultra APK")]
        public static void BuildPicoApk()
        {
            ShanghaiVRRegressionChecks.Validate();
            ShanghaiVRSimulationChecks.Validate();
            ShanghaiVRReleaseChecks.ValidateScene();
            AssetDatabase.SaveAssets();
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build-apk"));
            Directory.CreateDirectory(outDir);
            string apkPath = Path.Combine(outDir, "shanghai-vr-pico4u.apk");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.CleanBuildCache,
            };
            var res = BuildPipeline.BuildPlayer(opts);
            if (res.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                if (!File.Exists(apkPath) || new FileInfo(apkPath).Length == 0)
                    throw new InvalidOperationException("Build reported success without a non-empty APK.");
                Debug.Log($"PICO_APK_SUCCESS: {apkPath} ({new FileInfo(apkPath).Length} bytes)");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("APK 编译成功", $"安装包已生成：\n{apkPath}\n\n可直接无线传到 PICO 4 Ultra 文件管理器点击安装！", "好的");
            }
            else throw new InvalidOperationException($"APK build failed: {res.summary.result}, {res.summary.totalErrors} errors.");
        }

        private static void AddTracking(GameObject go, TrackedPoseDriver.DeviceType device, TrackedPoseDriver.TrackedPose pose)
        {
            var driver = go.AddComponent<TrackedPoseDriver>();
            if (!driver.SetPoseSource(device, pose))
                throw new InvalidOperationException("Invalid tracked pose: " + pose);
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.UseRelativeTransform = false;
        }
    }
}
#endif
